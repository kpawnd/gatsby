using System.Net.Sockets;
using System.Text.Json;
using Gatsby.Tools;

if (args.Length == 0)
{
    Console.WriteLine("gatsby <command>   e.g. gatsby run level=Train fights=3 | status | stop | scene | inspect Cls | hud 0 | render 0 | reload | ping");
    return 2;
}
string line = string.Join(" ", args);
GatsbyConnection connection;
try
{
    connection = await GatsbyConnection.OpenAsync();
}
catch (Exception error) when (error is SocketException or TimeoutException)
{
    Console.Error.WriteLine("Cuphead is not running with Gatsby (nothing on 127.0.0.1:48555).");
    return 1;
}
using var connectionLifetime = connection;
await connection.SendAsync(line);
var pretty = new JsonSerializerOptions { WriteIndented = true };
while (await connection.ReadLineAsync() is string got)
{
    if (got == ".") return 0;
    try
    {
        using var doc = JsonDocument.Parse(got);
        bool big = got.Length > 160;
        Console.WriteLine(big ? JsonSerializer.Serialize(doc.RootElement, pretty) : got);
    }
    catch (JsonException)
    {
        Console.WriteLine(got);
    }
}
return 0;
