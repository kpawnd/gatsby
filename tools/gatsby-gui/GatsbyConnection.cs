using System.Net.Sockets;
using System.Text;

namespace Gatsby.Tools;

internal sealed class GatsbyConnection : IDisposable
{
    private readonly TcpClient client;
    private readonly StreamReader reader;
    private readonly StreamWriter writer;

    private GatsbyConnection(TcpClient client)
    {
        this.client = client;
        client.NoDelay = true;
        var stream = client.GetStream();
        var encoding = new UTF8Encoding(false);
        reader = new StreamReader(stream, encoding);
        writer = new StreamWriter(stream, encoding) { AutoFlush = true, NewLine = "\n" };
    }

    public static async Task<GatsbyConnection> OpenAsync(CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        var client = new TcpClient();
        try
        {
            await client.ConnectAsync("127.0.0.1", 48555, timeout.Token);
            return new GatsbyConnection(client);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            client.Dispose();
            throw new TimeoutException("Gatsby did not accept a connection within five seconds.");
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public Task SendAsync(string command, CancellationToken cancellationToken = default) =>
        writer.WriteLineAsync(command.AsMemory(), cancellationToken);

    public ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken = default) =>
        reader.ReadLineAsync(cancellationToken);

    public void Dispose() => client.Dispose();
}
