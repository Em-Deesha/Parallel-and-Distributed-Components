// QuizServer.cs
// Simple quiz server. Run this and then connect multiple QuizClient instances.
// The server will wait for participants to connect. Type "start" to begin the quiz.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

class QuizServer
{
    private TcpListener listener;
    private ConcurrentDictionary<string, TcpClient> participants = new ConcurrentDictionary<string, TcpClient>();
    private ConcurrentDictionary<string, int> scores = new ConcurrentDictionary<string, int>();
    private CancellationTokenSource cts = new CancellationTokenSource();
    private List<Question> questions = new List<Question>();

    public QuizServer(int port)
    {
        listener = new TcpListener(IPAddress.Any, port);
        LoadSampleQuestions();
    }

    private void LoadSampleQuestions()
    {
        // Simple hard-coded questions. You can replace with JSON file load.
        questions.Add(new Question { Id = 1, Text = "What is 2 + 2?", Options = new[] { "2", "3", "4", "5" }, CorrectAnswer = "4", TimeLimitSeconds = 10 });
        questions.Add(new Question { Id = 2, Text = "Capital of Pakistan?", Options = new[] { "Lahore", "Islamabad", "Karachi", "Peshawar" }, CorrectAnswer = "Islamabad", TimeLimitSeconds = 12 });
        questions.Add(new Question { Id = 3, Text = "Which is a programming language?", Options = new[] { "HTML", "C#", "CSS", "HTTP" }, CorrectAnswer = "C#", TimeLimitSeconds = 10 });
    }

    public async Task StartAsync()
    {
        listener.Start();
        Console.WriteLine("Quiz server listening. Type 'start' to start quiz, 'quit' to stop.");

        _ = Task.Run(AcceptLoop);

        while (true)
        {
            var cmd = Console.ReadLine();
            if (cmd == "start")
            {
                if (participants.Count == 0)
                {
                    Console.WriteLine("No participants connected.");
                    continue;
                }
                await RunQuizAsync();
            }
            else if (cmd == "quit")
            {
                Stop();
                break;
            }
        }
    }

    private async Task AcceptLoop()
    {
        while (!cts.Token.IsCancellationRequested)
        {
            var client = await listener.AcceptTcpClientAsync();
            _ = Task.Run(() => HandleParticipant(client));
        }
    }

    private async Task HandleParticipant(TcpClient tcp)
    {
        var stream = tcp.GetStream();
        var reader = new StreamReader(stream, Encoding.UTF8, false, 1024, leaveOpen: true);
        var writer = new StreamWriter(stream, Encoding.UTF8, 1024, leaveOpen: true) { AutoFlush = true };

        // Expect first line: USERNAME:<name>
        string line = await reader.ReadLineAsync();
        if (line == null || !line.StartsWith("USERNAME:"))
        {
            tcp.Close();
            return;
        }
        var name = line.Substring("USERNAME:".Length).Trim();
        if (string.IsNullOrWhiteSpace(name)) name = "P" + Guid.NewGuid().ToString("N").Substring(0,6);

        participants.TryAdd(name, tcp);
        scores.TryAdd(name, 0);

        Console.WriteLine($"Participant '{name}' connected. Total: {participants.Count}.");

        // Keep read loop to detect disconnects and to optionally receive unsolicited messages.
        try
        {
            while (true)
            {
                var l = await reader.ReadLineAsync();
                if (l == null) break;
                // Server primarily controls quiz. Participant answers will be read in per-question tasks.
                // We can receive pings or other commands here.
            }
        }
        catch { /* disconnect */ }
        finally
        {
            participants.TryRemove(name, out _);
            scores.TryRemove(name, out _);
            tcp.Close();
            Console.WriteLine($"Participant '{name}' disconnected.");
        }
    }

    private async Task RunQuizAsync()
    {
        Console.WriteLine("Starting quiz for participants: " + string.Join(", ", participants.Keys));
        foreach (var q in questions)
        {
            Console.WriteLine($"Sending Q{q.Id}: {q.Text} (time {q.TimeLimitSeconds}s)");
            var tasks = new List<Task>();

            // Send question to all participants
            foreach (var kv in participants)
            {
                string name = kv.Key;
                var client = kv.Value;
                tasks.Add(SendQuestionToParticipantAsync(client, q));
            }
            await Task.WhenAll(tasks);

            // Collect answers in parallel with timeout
            var answerTasks = new List<Task<(string name, string answer)>>();
            foreach (var kv in participants)
            {
                string name = kv.Key;
                var client = kv.Value;
                answerTasks.Add(ReceiveAnswerFromParticipant(client, name, q.Id, q.TimeLimitSeconds));
            }

            var answers = await Task.WhenAll(answerTasks);

            // Score them
            foreach (var a in answers)
            {
                if (a.answer != null)
                {
                    bool correct = string.Equals(a.answer.Trim(), q.CorrectAnswer.Trim(), StringComparison.OrdinalIgnoreCase);
                    if (correct)
                    {
                        scores.AddOrUpdate(a.name, 1, (_, old) => old + 1);
                    }
                }
                // else: timed out or no answer
            }

            // Broadcast correct answer and interim scores
            string summary = $"Question {q.Id} answer: {q.CorrectAnswer}. Scores:";
            foreach (var kv in scores.OrderByDescending(s => s.Value))
            {
                summary += $" {kv.Key}={kv.Value}";
            }
            await BroadcastAsync("RESULT:" + summary);
            // small delay between questions
            await Task.Delay(1500);
        }

        // Final ranking
        var final = "FINAL SCORES:\n" + string.Join("\n", scores.OrderByDescending(s => s.Value).Select(kv => $"{kv.Key}: {kv.Value}"));
        await BroadcastAsync("FINAL:" + final);
        Console.WriteLine("Quiz finished.");
    }

    private async Task SendQuestionToParticipantAsync(TcpClient client, Question q)
    {
        try
        {
            var writer = new StreamWriter(client.GetStream(), Encoding.UTF8, 1024, leaveOpen: true) { AutoFlush = true };
            // Protocol: QUESTION:<id>|<timeLimitSeconds>|<text>|<opt1>;;<opt2>;;<opt3>...
            string optionsJoined = string.Join(";;", q.Options);
            string line = $"QUESTION:{q.Id}|{q.TimeLimitSeconds}|{q.Text}|{optionsJoined}";
            await writer.WriteLineAsync(line);
        }
        catch { /* ignore send errors */ }
    }

    private async Task<(string name, string answer)> ReceiveAnswerFromParticipant(TcpClient client, string name, int questionId, int timeLimitSec)
    {
        var stream = client.GetStream();
        var reader = new StreamReader(stream, Encoding.UTF8, false, 1024, leaveOpen: true);

        using var ctsTimeout = new CancellationTokenSource();
        var readTask = reader.ReadLineAsync();

        var delayTask = Task.Delay(timeLimitSec * 1000, ctsTimeout.Token);

        var completed = await Task.WhenAny(readTask, delayTask);

        if (completed == readTask)
        {
            ctsTimeout.Cancel(); // cancel delay
            string line = readTask.Result;
            if (line == null) return (name, null);

            // Expect answer format: ANSWER:<questionId>|<text>
            if (line.StartsWith("ANSWER:"))
            {
                var payload = line.Substring("ANSWER:".Length);
                var parts = payload.Split(new char[] { '|' }, 2);
                if (parts.Length == 2 && int.TryParse(parts[0], out int qid) && qid == questionId)
                {
                    return (name, parts[1]);
                }
            }
            // If other format or mismatch, ignore answer
            return (name, null);
        }
        else
        {
            // timed out
            return (name, null);
        }
    }

    private async Task BroadcastAsync(string message)
    {
        List<Task> tasks = new List<Task>();
        foreach (var kv in participants)
        {
            var client = kv.Value;
            try
            {
                var writer = new StreamWriter(client.GetStream(), Encoding.UTF8, 1024, leaveOpen: true) { AutoFlush = true };
                tasks.Add(writer.WriteLineAsync(message));
            }
            catch { }
        }
        await Task.WhenAll(tasks);
    }

    public void Stop()
    {
        cts.Cancel();
        listener.Stop();
        foreach (var c in participants.Values) c.Close();
    }

    static async Task Main(string[] args)
    {
        int port = 9100;
        if (args.Length > 0) int.TryParse(args[0], out port);
        var server = new QuizServer(port);
        await server.StartAsync();
    }

    class Question
    {
        public int Id { get; set; }
        public string Text { get; set; }
        public string[] Options { get; set; }
        public string CorrectAnswer { get; set; }
        public int TimeLimitSeconds { get; set; } = 15;
    }
}