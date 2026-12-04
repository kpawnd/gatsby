using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Gatsby
{
    public sealed class Bridge : IDisposable
    {
        private readonly int port;
        private readonly object gate = new object(), sendLock = new object();
        private readonly Queue<string> inbox = new Queue<string>();
        private TcpListener listener;
        private TcpClient client;
        private NetworkStream stream;
        private volatile bool running;
        private int connectionId, seenConnectionId;

        public Bridge(int port) => this.port = port;

        public bool Connected
        {
            get { lock (gate) return client != null; }
        }

        public void Start()
        {
            running = true;
            listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            new Thread(AcceptLoop) { IsBackground = true, Name = "Gatsby.Accept" }.Start();
        }

        public bool TakeNewConnection()
        {
            lock (gate)
            {
                if (connectionId == seenConnectionId || client == null) return false;
                seenConnectionId = connectionId;
                return true;
            }
        }

        private void AcceptLoop()
        {
            while (running)
            {
                TcpClient c;
                try
                {
                    c = listener.AcceptTcpClient();
                }
                catch (Exception)
                {
                    if (!running) return;
                    Thread.Sleep(200);
                    continue;
                }
                c.NoDelay = true;
                lock (gate)
                {
                    CloseClientLocked();
                    inbox.Clear();
                    client = c;
                    stream = c.GetStream();
                    connectionId++;
                    Monitor.PulseAll(gate);
                }
                Plugin.Log.LogInfo("Client connected.");
                new Thread(() => ReadLoop(c)) { IsBackground = true, Name = "Gatsby.Read" }.Start();
            }
        }

        private void ReadLoop(TcpClient c)
        {
            try
            {
                var reader = new StreamReader(c.GetStream(), new UTF8Encoding(false));
                string line;
                while (running && (line = reader.ReadLine()) != null)
                {
                    if (line.Length == 0) continue;
                    lock (gate)
                    {
                        if (client != c) return;
                        inbox.Enqueue(line);
                        Monitor.PulseAll(gate);
                    }
                }
            }
            catch (Exception)
            {
            }
            lock (gate)
            {
                if (client != c) return;
                CloseClientLocked();
                Monitor.PulseAll(gate);
                Plugin.Log.LogInfo("Client disconnected.");
            }
        }

        public bool TryReceive(out string line)
        {
            lock (gate)
            {
                line = inbox.Count > 0 ? inbox.Dequeue() : null;
                return line != null;
            }
        }

        public bool WaitReceive(int timeoutMs, out string line)
        {
            int deadline = Environment.TickCount + timeoutMs;
            line = null;
            lock (gate)
            {
                while (inbox.Count == 0)
                {
                    int remaining = deadline - Environment.TickCount;
                    if (client == null || remaining <= 0) return false;
                    Monitor.Wait(gate, remaining);
                }
                line = inbox.Dequeue();
                return true;
            }
        }

        public void Send(string json)
        {
            NetworkStream s;
            lock (gate) s = stream;
            if (s == null) return;
            byte[] bytes = Encoding.UTF8.GetBytes(json + "\n");
            try
            {
                lock (sendLock) s.Write(bytes, 0, bytes.Length);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Send failed: " + e.Message);
                lock (gate)
                {
                    CloseClientLocked();
                    Monitor.PulseAll(gate);
                }
            }
        }

        private void CloseClientLocked()
        {
            try { if (stream != null) stream.Close(); } catch (Exception) { }
            try { if (client != null) client.Close(); } catch (Exception) { }
            stream = null;
            client = null;
        }

        public void Dispose()
        {
            running = false;
            try { if (listener != null) listener.Stop(); } catch (Exception) { }
            lock (gate)
            {
                CloseClientLocked();
                Monitor.PulseAll(gate);
            }
        }
    }
}
