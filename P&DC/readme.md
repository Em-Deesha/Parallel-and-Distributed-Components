Task 1 — Collaborative Messaging Environment (easy wording)

How to run:
1. Start server:
   > dotnet run --project MessagingServerProject
   (or run compiled MessagingServer.exe)

2. Start clients (on same or different machines):
   > dotnet run --project MessagingClientProject

Protocol:
- Client sends "USERNAME:<name>" when connecting.
- Client sends "MSG:<text>" to broadcast.
- Client can send "PRIV:target|message" for private messages (server attempts to send only to target).
- Server sends messages to clients as "SERVERMSG:<text>".

Concurrency handling (short):
- Each client connection runs in its own asynchronous task (one Task per client).
- Received messages are put into a thread-safe queue (BlockingCollection).
- A single broadcaster task reads from that queue and forwards messages to all clients.
- Using a single broadcaster keeps message order consistent for everyone.
- For per-client storage we use ConcurrentDictionary so add/remove is safe.

Message management:
- Messages are timestamped on server.
- Server formats messages once and broadcasts them — clients display them.
- Private messages are sent directly to the target client (best-effort).

Optional:
- You can extend with timestamps, message history file, or GUI.
