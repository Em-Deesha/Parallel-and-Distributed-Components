// MessagingClient.cs
// Compile and run this as a console app. Provide username when prompted.
// Example: dotnet run

using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

class MessagingClient
{
    static async Task Main(string[] args)
    {
        Console.Write("Server IP : ");
        string ip = Console.ReadLine();
        if (string.IsNullOrWhiteSpace(ip)) ip = "192.168.10.10";

        Console.Write("Server Port (default 9000): ");
        string portStr = Console.ReadLine();
        int port = 9000;
        if (!string.IsNullOrWhiteSpace(portStr)) int.TryParse(portStr, out port);

        Console.Write("Choose a username: ");
        string username = Console.ReadLine();
        if (string.IsNullOrWhiteSpace(username)) username = "User" + new Random().Next(1000, 9999);

        using var client = new TcpClient();
        await client.ConnectAsync(ip, port);
        Console.WriteLine($"Connected to {ip}:{port}");

        var stream = client.GetStream();
        var reader = new StreamReader(stream, Encoding.UTF8, false, 1024, leaveOpen: true);
        var writer = new StreamWriter(stream, Encoding.UTF8, 1024, leaveOpen: true) { AutoFlush = true };

        // send username
        await writer.WriteLineAsync("USERNAME:" + username);

        var cts = new CancellationTokenSource();

        // Receiver
        var recvTask = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                string line;
                try
                {
                    line = await reader.ReadLineAsync();
                }
                catch { break; }
                if (line == null) break;

                if (line.StartsWith("SERVERMSG:"))
                {
                    Console.WriteLine(line.Substring("SERVERMSG:".Length));
                }
                else
                {
                    Console.WriteLine("[RAW] " + line);
                }
            }
        });

        Console.WriteLine("Type messages and press Enter. Type /quit to exit. To private message: /priv target message");

        while (true)
        {
            string input = Console.ReadLine();
            if (input == null) break;
            if (input.Trim().ToLower() == "/quit")
            {
                await writer.WriteLineAsync("QUIT");
                break;
            }
            else if (input.StartsWith("/priv "))
            {
                // format: /priv target message
                var rest = input.Substring(6);
                var idx = rest.IndexOf(' ');
                if (idx > 0)
                {
                    var target = rest.Substring(0, idx);
                    var msg = rest.Substring(idx + 1);
                    await writer.WriteLineAsync("PRIV:" + target + "|" + msg);
                }
                else
                {
                    Console.WriteLine("Usage: /priv target message");
                }
            }
            else
            {
                await writer.WriteLineAsync("MSG:" + input);
            }
        }

        cts.Cancel();
        client.Close();
        Console.WriteLine("Disconnected.");
    }
}