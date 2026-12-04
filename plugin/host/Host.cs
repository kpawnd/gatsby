using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using UnityEngine;

namespace Gatsby
{
    public interface IBrain
    {
        void Start();
        void Stop();
        void Update();
        void FixedStep();
        void OnGUI();
        void Command(string line);
    }

    public sealed class Host : MonoBehaviour
    {
        public static Host I;
        public static int PlayerHits, ParryCount;
        public static bool Practice;
        public static Action<Vector2, string> OnHit;

        private Bridge bridge;
        private IBrain brain;
        private string brainDir, loadedFile = "";
        private DateTime loadedStamp;
        private float nextCheck;
        private readonly Dictionary<string, int> errors = new Dictionary<string, int>();

        public static void Reply(string line) => I.bridge.Send(line);

        public static void Done(string line = null)
        {
            if (line != null) Reply(line);
            Reply(".");
        }

        private void Awake()
        {
            I = this;
            Application.runInBackground = true;
            brainDir = Path.Combine(Path.Combine(BepInEx.Paths.BepInExRootPath, "gatsby"), "brain");
            Directory.CreateDirectory(brainDir);
            bridge = new Bridge(Plugin.Port.Value);
            try
            {
                bridge.Start();
                Plugin.Log.LogInfo("Listening on 127.0.0.1:" + Plugin.Port.Value);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Could not open port " + Plugin.Port.Value + ": " + e.Message);
            }
            StartCoroutine(Ticks());
        }

        private void OnDestroy()
        {
            Unload();
            if (bridge != null) bridge.Dispose();
        }

        private IEnumerator Ticks()
        {
            var end = new WaitForFixedUpdate();
            while (true)
            {
                yield return end;
                InputOverride.CompletedSteps++;
                if (brain != null) Safe("FixedStep", brain.FixedStep);
            }
        }

        private void Update()
        {
            if (Time.realtimeSinceStartup >= nextCheck)
            {
                nextCheck = Time.realtimeSinceStartup + 0.5f;
                Load(false);
            }
            bridge.TakeNewConnection();
            while (bridge.TryReceive(out string line))
            {
                line = line.Trim();
                if (line == "reload") Done(Load(true));
                else if (line == "ping") Done("{\"host\":\"" + Plugin.Version + "\",\"brain\":\"" + Path.GetFileName(loadedFile) + "\"}");
                else if (brain == null) Done("{\"error\":\"no brain loaded\"}");
                else Safe("Command", () => brain.Command(line), true);
            }
            if (brain != null && Input.GetKeyDown(Plugin.ReleaseKey.Value)) Safe("Command", () => brain.Command("stop"));
            if (brain != null) Safe("Update", brain.Update);
        }

        private void OnGUI()
        {
            if (brain != null) Safe("OnGUI", brain.OnGUI);
        }

        private void Safe(string where, Action a, bool reply = false)
        {
            try
            {
                a();
            }
            catch (Exception e)
            {
                string key = where + e.GetType().Name + e.Message;
                errors.TryGetValue(key, out int n);
                errors[key] = n + 1;
                if (n < 3) Plugin.Log.LogError(where + ": " + e);
                if (reply) Done("{\"error\":\"" + e.GetType().Name + ": " + e.Message.Replace("\"", "'") + "\"}");
            }
        }

        private string Load(bool force)
        {
            FileInfo newest = new DirectoryInfo(brainDir).GetFiles("*.dll").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
            if (newest == null) return "{\"error\":\"no brain dll in " + brainDir.Replace("\\", "/") + "\"}";
            if (!force && newest.FullName == loadedFile && newest.LastWriteTimeUtc == loadedStamp) return null;
            if (DateTime.UtcNow - newest.LastWriteTimeUtc < TimeSpan.FromSeconds(0.5)) return null;
            try
            {
                byte[] bytes = File.ReadAllBytes(newest.FullName);
                var def = AssemblyDefinition.ReadAssembly(new MemoryStream(bytes));
                def.Name.Name = def.Name.Name + "-" + DateTime.UtcNow.Ticks;
                var ms = new MemoryStream();
                def.Write(ms);
                Assembly asm = Assembly.Load(ms.ToArray());
                Type t = asm.GetTypes().First(x => typeof(IBrain).IsAssignableFrom(x) && !x.IsAbstract);
                var next = (IBrain)Activator.CreateInstance(t);
                Unload();
                brain = next;
                loadedFile = newest.FullName;
                loadedStamp = newest.LastWriteTimeUtc;
                errors.Clear();
                brain.Start();
                Plugin.Log.LogInfo("Brain loaded: " + newest.Name + " " + loadedStamp.ToLocalTime().ToString("HH:mm:ss"));
                return "{\"loaded\":\"" + newest.Name + "\"}";
            }
            catch (Exception e)
            {
                loadedFile = newest.FullName;
                loadedStamp = newest.LastWriteTimeUtc;
                Plugin.Log.LogError("Brain load failed: " + e);
                return "{\"error\":\"load failed: " + e.Message.Replace("\"", "'") + "\"}";
            }
        }

        private void Unload()
        {
            if (brain != null) Safe("Stop", brain.Stop);
            brain = null;
            OnHit = null;
            Practice = false;
            InputOverride.Neutral();
            InputOverride.Active = false;
            Time.timeScale = 1f;
            Time.captureFramerate = 0;
        }
    }
}
