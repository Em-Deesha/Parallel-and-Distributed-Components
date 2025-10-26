Task 2 — Networked Quiz Coordinator (easy wording)

How to run:
1. Start server:
   > dotnet run --project QuizServerProject
   (Wait for participants to join, then type 'start' in server console)

2. Start clients:
   > dotnet run --project QuizClientProject
   Enter server IP, port, and username.

Protocol overview:
- Clients send "USERNAME:<name>" on connect.
- Server sends QUESTION messages:
  QUESTION:<id>|<timeLimitSeconds>|<text>|<opt1>;;<opt2>;;...
- Clients send answers as:
  ANSWER:<questionId>|<your answer text>
- Server broadcasts results:
  RESULT:<summary>
  FINAL:<final scores>

Concurrency and timing (easy):
- Each participant connection runs in its own task (async).
- Server sends question to all participants, then starts parallel tasks to wait for answers.
- Each participant's answer is awaited with a timeout (time limit). If no answer is received in time, it's treated as no answer.
- Scores are kept in a thread-safe dictionary (ConcurrentDictionary) so many tasks can update scores safely.
- This way, one slow participant doesn't block others (parallel execution).

Data handling:
- Questions are stored as a list (can be read from JSON).
- Question delivery uses a fixed message format so all clients parse the question the same way.

Scoring:
- Simple grading: +1 for a correct answer.
- Ranking is computed by sorting scores descending.

Enhancements you can add:
- Randomize question order, partial credit, time-based bonuses, persistent storage (file/DB), GUI client.
