// MessagingServer.cs
// Compile with: dotnet new console; replace Program.cs with this file content, or compile directly.
// Run server: dotnet run (after building)

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

class MessagingServer
{
    private TcpListener listener;
    private readonly ConcurrentDictionary<string, TcpClient> clients = new ConcurrentDictionary<string, TcpClient>();
    private readonly BlockingCollection<(string fromUser, string message, DateTime ts)> broadcastQueue = new BlockingCollection<(string, string, DateTime)>();
    private CancellationTokenSource cts = new CancellationTokenSource();

    public MessagingServer(int port)
    {
        listener = new TcpListener(IPAddress.Any, port);
    }

    public async Task StartAsync()
    {
        listener.Start();
        Console.WriteLine($"[Server] Listening on port {((IPEndPoint)listener.LocalEndpoint).Port}");
        _ = Task.Run(() => BroadcasterLoop(cts.Token));

        while (!cts.Token.IsCancellationRequested)
        {
            var tcp = await listener.AcceptTcpClientAsync();
            _ = Task.Run(() => HandleClientAsync(tcp, cts.Token));
        }
    }

    private async Task HandleClientAsync(TcpClient tcp, CancellationToken token)
    {
        var stream = tcp.GetStream();
        using var reader = new StreamReader(stream, Encoding.UTF8, false, 1024, leaveOpen: true);
        using var writer = new StreamWriter(stream, Encoding.UTF8, 1024, leaveOpen: true) { AutoFlush = true };

        // First line expected: USERNAME:<name>
        string first = await reader.ReadLineAsync();
        if (first == null || !first.StartsWith("USERNAME:"))
        {
            tcp.Close();
            return;
        }

        string username = first.Substring("USERNAME:".Length).Trim();
        if (string.IsNullOrWhiteSpace(username))
        {
            username = "User" + Guid.NewGuid().ToString("N").Substring(0, 6);
        }

        if (!clients.TryAdd(username, tcp))
        {
            // name collision -> add suffix
            username += "_" + Guid.NewGuid().ToString("N").Substring(0, 4);
            clients.TryAdd(username, tcp);
        }

        Console.WriteLine($"[Server] {username} connected.");
        // Notify others
        broadcastQueue.Add(( "Server", $"{username} has joined the chat.", DateTime.UtcNow ));

        try
        {
            while (!token.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync();
                if (line == null) break;

                // Protocol:
                // MSG:<text>
                // QUIT
                if (line == "QUIT")
                {
                    break;
                }
                else if (line.StartsWith("MSG:"))
                {
                    string msg = line.Substring("MSG:".Length);
                    broadcastQueue.Add((username, msg, DateTime.UtcNow));
                }
                else if (line.StartsWith("PRIV:")) // optional private message: PRIV:target|message
                {
                    string payload = line.Substring("PRIV:".Length);
                    var parts = payload.Split(new char[] { '|' }, 2);
                    if (parts.Length == 2)
                    {
                        string target = parts[0];
                        string msg = parts[1];
                        await SendDirectAsync(username, target, msg);
                    }
                }
                // ignore unknown
            }
        }
        catch (IOException) { /* client disconnected */ }
        finally
        {
            Console.WriteLine($"[Server] {username} disconnected.");
            clients.TryRemove(username, out _);
            broadcastQueue.Add(( "Server", $"{username} has left the chat.", DateTime.UtcNow ));
            tcp.Close();
        }
    }

    private async Task SendDirectAsync(string fromUser, string toUser, string msg)
    {
        if (clients.TryGetValue(toUser, out var targetClient))
        {
            try
            {
                var writer = new StreamWriter(targetClient.GetStream(), Encoding.UTF8, 1024, leaveOpen: true) { AutoFlush = true };
                string outLine = $"[PRIVATE] {fromUser}: {msg}";
                await writer.WriteLineAsync("SERVERMSG:" + outLine);
            }
            catch { /* ignore send failures */ }
        }
    }

    private async Task BroadcasterLoop(CancellationToken token)
    {
        foreach (var item in broadcastQueue.GetConsumingEnumerable(token))
        {
            string formatted = $"[{item.ts.ToLocalTime():HH:mm:ss}] {item.fromUser}: {item.message}";
            foreach (var kvp in clients)
            {
                var client = kvp.Value;
                try
                {
                    var writer = new StreamWriter(client.GetStream(), Encoding.UTF8, 1024, leaveOpen: true) { AutoFlush = true };
                    await writer.WriteLineAsync("SERVERMSG:" + formatted);
                }
                catch
                {
                    // ignore; client may have disconnected
                }
            }
        }
    }

    public void Stop()
    {
        cts.Cancel();
        broadcastQueue.CompleteAdding();
        listener.Stop();
        foreach (var c in clients.Values) c.Close();
    }

    static async Task Main(string[] args)
    {
        int port = 9000;
        if (args.Length > 0) int.TryParse(args[0], out port);
        var server = new MessagingServer(port);
        Console.WriteLine("Press Enter to stop server.");
        var serverTask = server.StartAsync();
        Console.ReadLine();
        server.Stop();
        await serverTask;
    }
}