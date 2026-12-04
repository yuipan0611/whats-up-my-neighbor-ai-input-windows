using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using NekoChat.Core.Classroom.Transport;
using NekoChat.Core.Classroom.Wire;
using NekoChat.Core.Presence;
using NekoChat.Core.Roster;
using NekoChat.Core.Storage;

namespace NekoChat.Tests;

/// <summary>D-38 classroom presence (green online / grey offline), spec windows-lite/docs/specs/presence.md PS-01..PS-11.</summary>
internal static class ClassroomPresenceChecks
{
    private sealed class ManualClock : TimeProvider
    {
        private long _timestamp = 1_000_000;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Interlocked.Read(ref _timestamp);
        public void Advance(TimeSpan span) => Interlocked.Add(ref _timestamp, (long)(span.TotalSeconds * 1000));
    }

    private sealed class FakeProber : IClassroomPresenceProber
    {
        private int _running, _maxRunning;
        internal readonly Dictionary<string, ClassroomProbeOutcome> Outcomes = new(StringComparer.Ordinal);
        internal readonly List<string> Calls = [];
        internal TaskCompletionSource Gate = CompletedGate();
        internal bool Throw;
        internal int MaxRunning => Volatile.Read(ref _maxRunning);
        internal int CallCount { get { lock (Calls) return Calls.Count; } }
        internal static TaskCompletionSource CompletedGate() { var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); gate.SetResult(); return gate; }

        public async Task<ClassroomProbeOutcome> ProbeAsync(string ip, int port, CancellationToken cancellation)
        {
            lock (Calls) Calls.Add(ip);
            int running = Interlocked.Increment(ref _running);
            int seen;
            while (running > (seen = Volatile.Read(ref _maxRunning)) && Interlocked.CompareExchange(ref _maxRunning, running, seen) != seen) { }
            try
            {
                await Gate.Task.WaitAsync(cancellation);
                if (Throw) throw new InvalidOperationException("prober bug");
                lock (Outcomes) return Outcomes.TryGetValue(ip, out var outcome) ? outcome : ClassroomProbeOutcome.Refused;
            }
            finally { Interlocked.Decrement(ref _running); }
        }
    }

    private static async Task WaitFor(Func<bool> predicate, string label, int seconds = 10)
    {
        var watch = Stopwatch.StartNew();
        while (!predicate())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(seconds)) throw new Exception("ClassroomPresence: timed out waiting for " + label);
            await Task.Delay(10);
        }
    }

    public static async Task<int> Run()
    {
        int checks = 0;
        void Check(bool value, string label) { checks++; if (!value) throw new Exception("ClassroomPresence: " + label); }
        ControllerChecks(Check);
        LoadChecks(Check);
        await ServiceChecks(Check);
        await ProberChecks(Check);
        await SendCoexistenceChecks(Check);
        OutboxWakeChecks(Check);
        Console.WriteLine($"Classroom presence checks passed: {checks}.");
        return checks;
    }

    private static void ControllerChecks(Action<bool, string> check)
    {
        const string selected = "192.168.50.10", other = "192.168.50.11", third = "192.168.50.12";
        var clock = new ManualClock();
        var presence = new ClassroomPresenceController(clock, () => 0.5);

        check(!presence.IsOnline(selected) && presence.OnlineIps().Count == 0, "PS-04 everyone starts grey before any answer");
        presence.SetView(false, [selected, other], selected);
        check(presence.TakeDue(4).Count == 0, "PS-06 hidden window starts no probes");

        presence.SetView(true, [selected, other, third], selected);
        var first = presence.TakeDue(4);
        check(first.Count == 1 && first[0].Ip == selected, "PS-06 selected conversation is probed at once; other rows spread over the first seconds");
        check(presence.TakeDue(4).Count == 0, "a probe in flight is never issued twice");
        clock.Advance(TimeSpan.FromSeconds(5));
        var spread = presence.TakeDue(4);
        check(spread.Count == 2 && spread.All(t => t.Ip != selected), "first-show spread releases the visible rows");

        check(presence.Complete(first[0], ClassroomProbeOutcome.Online), "PS-01 hello answer turns grey to green");
        check(presence.IsOnline(selected), "selected is green after success");
        check(!presence.Complete(first[0], ClassroomProbeOutcome.Online), "a completed ticket cannot be applied twice");
        check(!presence.Complete(spread[0], ClassroomProbeOutcome.Foreign) && !presence.IsOnline(spread[0].Ip), "PS-01 a non-NekoChat answer stays grey");
        check(presence.Complete(spread[1], ClassroomProbeOutcome.Legacy) && presence.IsOnline(spread[1].Ip), "an older NekoChat answering the legacy body counts as online");

        // Selected interval 15s (random 0.5 -> no jitter offset); the success happened 5s ago.
        clock.Advance(TimeSpan.FromSeconds(14.9));
        check(presence.TakeDue(4).All(t => t.Ip != selected), "PS-04 selected not re-probed before 15s");
        clock.Advance(TimeSpan.FromSeconds(0.2));
        var again = presence.TakeDue(4).SingleOrDefault(t => t.Ip == selected);
        check(again is not null, "selected re-probed at 15s");

        check(!presence.Complete(again!, ClassroomProbeOutcome.Timeout) && presence.IsOnline(selected), "PS-04 one failed probe inside the TTL does not turn green to grey");
        clock.Advance(TimeSpan.FromSeconds(45 - 15.1));
        check(!presence.IsOnline(selected), "PS-04 selected turns grey 45s after the last success");
        check(presence.IsOnline(spread[1].Ip), "PS-04 a visible row keeps its 90s TTL");
        clock.Advance(TimeSpan.FromSeconds(90 - 40 + 0.1));
        check(!presence.IsOnline(spread[1].Ip), "PS-04 visible row turns grey 90s after the last success");

        // Three failures in a row slow the row down to 120s.
        var slow = new ClassroomPresenceController(clock, () => 0.5);
        slow.SetView(true, [], third);
        for (int i = 0; i < ClassroomPresenceController.FailuresBeforeSlow; i++)
        {
            var ticket = slow.TakeDue(4).Single();
            slow.Complete(ticket, ClassroomProbeOutcome.Refused);
            clock.Advance(TimeSpan.FromSeconds(15));
        }
        clock.Advance(TimeSpan.FromSeconds(120 - 15 - 0.1));
        check(slow.TakeDue(4).Count == 0, "PS-06 after three failures the next probe waits 120s");
        clock.Advance(TimeSpan.FromSeconds(0.2));
        var revived = slow.TakeDue(4).Single();
        check(slow.Complete(revived, ClassroomProbeOutcome.Online), "a slowed row turns green as soon as it answers");

        var backoff = new ClassroomPresenceController(clock, () => 0.5);
        backoff.SetView(true, [], third);
        for (int i = 0; i < ClassroomPresenceController.FailuresBeforeSlow; i++)
        {
            backoff.Complete(backoff.TakeDue(4).Single(), ClassroomProbeOutcome.Refused);
            if (i < ClassroomPresenceController.FailuresBeforeSlow - 1) clock.Advance(TimeSpan.FromSeconds(15));
        }
        backoff.SetView(true, [other], null);
        backoff.SetView(true, [third], third);
        clock.Advance(TimeSpan.FromSeconds(1));
        check(backoff.TakeDue(4).All(t => t.Ip != third), "PS-06 scrolling away and back or reselecting keeps the 120s back-off");
        check(backoff.ObserveSuccess(third), "passive success after three failures turns the row green");
        clock.Advance(TimeSpan.FromSeconds(15.1));
        check(backoff.TakeDue(4).Any(t => t.Ip == third), "a passive success replaces the 120s back-off with the normal interval");

        // PS-05 passive evidence.
        var passive = new ClassroomPresenceController(clock, () => 0.5);
        check(passive.ObserveSuccess(other) && passive.IsOnline(other), "PS-05 a peer reaching us turns it green without a probe");
        check(!passive.ObserveSuccess(other), "a second observation is not a new grey-to-green transition");
        foreach (string invalid in new[] { "", "abc", "::1", "010.0.0.1", "192.168.1.300" })
            check(!passive.ObserveSuccess(invalid) && !passive.IsOnline(invalid), "only canonical IPv4 is tracked: " + invalid);
        passive.SetView(true, [other], null);
        check(passive.TakeDue(4).Count == 0, "PS-05 a fresh observation postpones the next probe");

        // Resume after sleep: everything stale turns grey and is probed again; old tickets are ignored.
        var resume = new ClassroomPresenceController(clock, () => 0.5);
        resume.SetView(true, [], selected);
        var pending = resume.TakeDue(4).Single();
        resume.ObserveSuccess(other);
        resume.Reset();
        check(!resume.IsOnline(other), "resume turns every row grey");
        check(!resume.Complete(pending, ClassroomProbeOutcome.Online) && !resume.IsOnline(selected), "a probe started before resume cannot turn the row green");
        check(resume.TakeDue(4).Single().Ip == selected, "resume probes the visible rows again at once");

        // PS-06 hiding stops new probes, keeps state, and the TTL keeps running.
        var hide = new ClassroomPresenceController(clock, () => 0.5);
        hide.SetView(true, [], selected);
        hide.Complete(hide.TakeDue(4).Single(), ClassroomProbeOutcome.Online);
        hide.SetView(false, [], selected);
        clock.Advance(TimeSpan.FromSeconds(20));
        check(hide.TakeDue(4).Count == 0 && hide.IsOnline(selected), "PS-06 hidden window keeps the state but starts nothing");
        clock.Advance(TimeSpan.FromSeconds(30));
        check(!hide.IsOnline(selected), "PS-06 TTL keeps running while hidden");

        // PS-05: passive evidence only postpones; it never pulls a scheduled probe earlier.
        double roll = 0.0;
        var postpone = new ClassroomPresenceController(clock, () => roll);
        postpone.SetView(true, [other], null);
        roll = 1.0;
        postpone.Complete(postpone.TakeDue(4).Single(), ClassroomProbeOutcome.Online); // next probe in 36s (30s +20%)
        roll = 0.0;
        clock.Advance(TimeSpan.FromSeconds(1));
        postpone.ObserveSuccess(other); // a fresh 24s interval would land at 25s
        clock.Advance(TimeSpan.FromSeconds(30));
        check(postpone.TakeDue(4).Count == 0, "PS-05 a passive hello never brings the next probe forward");
        clock.Advance(TimeSpan.FromSeconds(5.1));
        check(postpone.TakeDue(4).Single().Ip == other, "the original schedule still applies");

        // PS-08: removed/blocked addresses are ignored and forgotten; unknown addresses (new automatic contacts) still count.
        var excluded = new ClassroomPresenceController(clock, () => 0.5);
        excluded.SetExcluded([selected]);
        check(!excluded.ObserveSuccess(selected) && !excluded.IsOnline(selected), "PS-08 a removed or blocked contact never turns green from passive traffic");
        check(excluded.ObserveSuccess(third) && excluded.IsOnline(third), "a brand-new automatic contact turns green from its first message");
        excluded.SetView(true, [selected, other], selected);
        clock.Advance(TimeSpan.FromSeconds(5)); // first-show spread (0.5 x 10s)
        check(excluded.TakeDue(4).Select(t => t.Ip).SequenceEqual([other]), "PS-08 excluded rows and selection are never probed");
        excluded.SetExcluded([selected, third]);
        check(!excluded.IsOnline(third), "removing a contact forgets its presence");
        excluded.SetExcluded([selected]);
        check(!excluded.IsOnline(third), "re-adding a contact starts grey, not from traffic seen before removal");
        check(excluded.ObserveSuccess(third), "a re-added contact turns green again from new traffic");
        excluded.Exclude(third);
        check(!excluded.IsOnline(third) && !excluded.ObserveSuccess(third), "an immediate exclusion forgets the peer and ignores later traffic");

        var slots = new ClassroomPresenceController(clock, () => 0.0);
        slots.SetView(true, Enumerable.Range(1, 10).Select(i => "192.168.60." + i), null);
        check(slots.TakeDue(4).Count == 4 && slots.TakeDue(2).Count == 2 && slots.TakeDue(0).Count == 0, "TakeDue never issues more than the free slots");
    }

    /// <summary>PS-03/PS-07: simulated worst case, every row visible and answering, probes complete at once.</summary>
    private static void LoadChecks(Action<bool, string> check)
    {
        var clock = new ManualClock();
        var random = new Random(7);
        var presence = new ClassroomPresenceController(clock, random.NextDouble);
        string selected = "192.168.70.1";
        var ips = Enumerable.Range(1, 36).Select(i => "192.168.70." + i).ToArray();
        presence.SetView(true, ips, selected);
        var probes = ips.ToDictionary(ip => ip, _ => new List<double>(), StringComparer.Ordinal);
        const int seconds = 600;
        for (int step = 0; step <= seconds * 4; step++)
        {
            foreach (var ticket in presence.TakeDue(ClassroomPresenceService.MaxInFlight))
            {
                probes[ticket.Ip].Add(step / 4.0);
                presence.Complete(ticket, ClassroomProbeOutcome.Online);
            }
            clock.Advance(TimeSpan.FromMilliseconds(250));
        }
        static double MinGap(List<double> times) => times.Zip(times.Skip(1), (a, b) => b - a).DefaultIfEmpty(double.MaxValue).Min();
        check(MinGap(probes[selected]) >= 12 - 0.25, "PS-07 selected peer is probed at most every 12s (15s -20%)");
        check(ips.Where(ip => ip != selected).All(ip => MinGap(probes[ip]) >= 24 - 0.25), "PS-07 visible peers are probed at most every 24s (30s -20%)");
        int windowMax = probes[selected].Select(start => probes[selected].Count(t => t >= start && t < start + 60)).Max();
        check(windowMax <= 5, "PS-03 at most 5 probe sessions per source per 60s, far under the 16-session table");
        double perMinute = probes.Values.Sum(list => list.Count) / (seconds / 60.0);
        check(perMinute <= 36 * 60 / 24.0 + 5, $"PS-07 whole roster stays under the load bound ({perMinute:0.0}/min)");
        check(ips.All(ip => probes[ip].Count > 0 && presence.IsOnline(ip)), "every visible peer is checked and green in the steady state");
    }

    private static async Task ServiceChecks(Action<bool, string> check)
    {
        var clock = new ManualClock();
        var prober = new FakeProber { Gate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var ips = Enumerable.Range(1, 10).Select(i => "192.168.80." + i).ToArray();
        foreach (string ip in ips) prober.Outcomes[ip] = ClassroomProbeOutcome.Online;
        var service = new ClassroomPresenceService(prober, 8768, clock, () => 0.0) { TickInterval = TimeSpan.FromMilliseconds(10) };
        int changed = 0; var cameOnline = new List<string>();
        service.StateChanged += () => Interlocked.Increment(ref changed);
        service.CameOnline += ip => { lock (cameOnline) cameOnline.Add(ip); };
        service.Start();
        service.SetView(true, ips, ips[0]);
        await WaitFor(() => service.InFlight == ClassroomPresenceService.MaxInFlight, "four probes in flight");
        await Task.Delay(100);
        check(prober.MaxRunning == ClassroomPresenceService.MaxInFlight && service.MaxObservedInFlight == ClassroomPresenceService.MaxInFlight, "at most four probes run at once");
        prober.Gate.SetResult();
        await WaitFor(() => ips.All(service.IsOnline), "all green");
        // CameOnline is raised after the service lock is released, so wait for the last callback instead of racing it.
        await WaitFor(() => { lock (cameOnline) return cameOnline.Count >= ips.Length; }, "all CameOnline callbacks");
        check(Volatile.Read(ref changed) > 0, "StateChanged raised when the green set changes");
        lock (cameOnline) check(cameOnline.OrderBy(ip => ip).SequenceEqual(ips.OrderBy(ip => ip)), "PS-10 CameOnline fires once per grey-to-green peer");
        check(service.Count(ClassroomProbeOutcome.Online) == ips.Length, "PS-15 outcomes are counted by class only");

        service.SetView(false, ips, ips[0]);
        int calls = prober.CallCount;
        clock.Advance(TimeSpan.FromSeconds(200));
        await Task.Delay(150);
        check(prober.CallCount == calls, "PS-06 hidden window starts no new probes");
        await WaitFor(() => !ips.Any(service.IsOnline), "TTL expiry while hidden");

        service.ObserveSuccess("192.168.80.99");
        lock (cameOnline) check(cameOnline.Contains("192.168.80.99") && service.IsOnline("192.168.80.99"), "PS-05 passive success raises CameOnline");

        prober.Throw = true;
        service.SetView(true, ["192.168.80.50"], null);
        await WaitFor(() => service.Count(ClassroomProbeOutcome.Failed) >= 1, "prober exception counted");
        check(!service.IsOnline("192.168.80.50"), "a prober bug counts as a failure, never green");
        prober.Throw = false;

        await DisposeWaitsForCallbacks(check);

        prober.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        service.SetView(true, ["192.168.80.60"], "192.168.80.60");
        clock.Advance(TimeSpan.FromSeconds(200));
        await WaitFor(() => service.InFlight > 0, "held probe before dispose");
        var dispose = service.DisposeAsync().AsTask();
        check(await Task.WhenAny(dispose, Task.Delay(5000)) == dispose, "dispose cancels probes in flight and returns");
        service.ObserveSuccess("192.168.80.61");
        check(!service.IsOnline("192.168.80.61"), "a disposed service ignores late observations");
    }

    /// <summary>A second, concurrent DisposeAsync must not return while a probe callback from the first is still running.</summary>
    private static async Task DisposeWaitsForCallbacks(Action<bool, string> check)
    {
        var prober = new FakeProber();
        prober.Outcomes["192.168.81.1"] = ClassroomProbeOutcome.Online;
        var service = new ClassroomPresenceService(prober, 8768, new ManualClock(), () => 0.0) { TickInterval = TimeSpan.FromMilliseconds(10) };
        using var inCallback = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        service.CameOnline += _ => { inCallback.Set(); release.Wait(TimeSpan.FromSeconds(10)); };
        service.Start();
        service.SetView(true, ["192.168.81.1"], null);
        check(inCallback.Wait(TimeSpan.FromSeconds(10)), "probe reached its CameOnline callback");
        var first = service.DisposeAsync().AsTask();
        var second = service.DisposeAsync().AsTask();
        await Task.Delay(200);
        check(!first.IsCompleted && !second.IsCompleted, "neither disposer returns while a callback is still running");
        release.Set();
        check(await Task.WhenAny(Task.WhenAll(first, second), Task.Delay(5000)) != null && first.IsCompletedSuccessfully && second.IsCompletedSuccessfully,
            "both disposers return after the callback finishes");
    }

    private static async Task ProberChecks(Action<bool, string> check)
    {
        using var prober = new ClassroomHelloProber();
        var adapter = new ClassroomEndpointAdapter(capabilities: ["msg.plain", "receipt.read"]);
        adapter.SetReady(true);
        await using (var listener = new ClassroomTcpListener(adapter, new() { BindAddress = IPAddress.Loopback, Port = 0 }))
        {
            listener.Start();
            check(await prober.ProbeAsync("127.0.0.1", listener.Port, default) == ClassroomProbeOutcome.Online, "PS-01 a real NekoChat listener answers hello: online");
            adapter.SetReady(false);
            check(await prober.ProbeAsync("127.0.0.1", listener.Port, default) != ClassroomProbeOutcome.Online, "a listener that is not ready is not green");
        }

        string legacyBody = "{\"error\":\"empty_text\"}";
        check(await ProbeRaw(prober, $"HTTP/1.1 400 Bad Request\r\nContent-Type: application/json\r\nContent-Length: {legacyBody.Length}\r\nConnection: close\r\n\r\n{legacyBody}") == ClassroomProbeOutcome.Legacy,
            "an older NekoChat (exact legacy 400 body) counts as online");
        check(await ProbeRaw(prober, "HTTP/1.1 400 Bad Request\r\nContent-Type: application/json\r\nContent-Length: 17\r\nConnection: close\r\n\r\n{\"error\":\"other\"}") == ClassroomProbeOutcome.Foreign,
            "any other 400 body is foreign");
        check(await ProbeRaw(prober, "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 11\r\nConnection: close\r\n\r\n{\"ok\":true}") == ClassroomProbeOutcome.Foreign,
            "PS-01 an HTTP 200 that is not a valid HelloOk stays grey");
        check(await ProbeRaw(prober, "HTTP/1.1 404 Not Found\r\nContent-Type: text/html\r\nContent-Length: 9\r\nConnection: close\r\n\r\nnot found") == ClassroomProbeOutcome.Foreign,
            "a web server on the port stays grey");
        check(await ProbeRaw(prober, "SSH-2.0-OpenSSH\r\n") is not ClassroomProbeOutcome.Online and not ClassroomProbeOutcome.Legacy, "a non-HTTP service stays grey");

        var closed = new TcpListener(IPAddress.Loopback, 0); closed.Start(); int closedPort = ((IPEndPoint)closed.LocalEndpoint).Port; closed.Stop();
        var watch = Stopwatch.StartNew();
        var refused = await prober.ProbeAsync("127.0.0.1", closedPort, default);
        check(refused is ClassroomProbeOutcome.Refused or ClassroomProbeOutcome.Timeout && watch.Elapsed < TimeSpan.FromSeconds(4), $"closed port is grey within the deadline ({refused}, {watch.ElapsedMilliseconds}ms)");

        var silent = new TcpListener(IPAddress.Loopback, 0); silent.Start();
        try
        {
            var accept = silent.AcceptTcpClientAsync();
            watch.Restart();
            var timeout = await prober.ProbeAsync("127.0.0.1", ((IPEndPoint)silent.LocalEndpoint).Port, default);
            check(timeout == ClassroomProbeOutcome.Timeout && watch.Elapsed >= TimeSpan.FromSeconds(1.5) && watch.Elapsed < TimeSpan.FromSeconds(4),
                $"PS-02 a silent peer times out after about 2s ({watch.ElapsedMilliseconds}ms)");
            (await accept).Dispose();
        }
        finally { silent.Stop(); }

        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        bool threw = false;
        try { await prober.ProbeAsync("127.0.0.1", closedPort, cancelled.Token); } catch (OperationCanceledException) { threw = true; }
        check(threw, "caller cancellation is not reported as a timeout");
        check(await prober.ProbeAsync("not-an-ip", 8768, default) == ClassroomProbeOutcome.Failed && await prober.ProbeAsync("127.0.0.1", 0, default) == ClassroomProbeOutcome.Failed,
            "invalid targets fail without network I/O");
    }

    private static async Task<ClassroomProbeOutcome> ProbeRaw(ClassroomHelloProber prober, string response)
    {
        var server = new TcpListener(IPAddress.Loopback, 0); server.Start();
        try
        {
            var serve = Task.Run(async () =>
            {
                using var client = await server.AcceptTcpClientAsync();
                var stream = client.GetStream();
                await ReadWholeRequest(stream);
                await stream.WriteAsync(Encoding.ASCII.GetBytes(response));
                await stream.FlushAsync();
                client.Client.Shutdown(SocketShutdown.Send);
                await Task.Delay(200);
            });
            var outcome = await prober.ProbeAsync("127.0.0.1", ((IPEndPoint)server.LocalEndpoint).Port, default);
            try { await serve.WaitAsync(TimeSpan.FromSeconds(5)); } catch (Exception) { }
            return outcome;
        }
        finally { server.Stop(); }
    }

    /// <summary>Reads headers and the Content-Length body so closing the socket never resets the client (Windows sends RST on unread data).</summary>
    private static async Task ReadWholeRequest(NetworkStream stream)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        var received = new List<byte>();
        var buffer = new byte[4096];
        try
        {
            while (true)
            {
                string text = Encoding.ASCII.GetString(received.ToArray());
                int headerEnd = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                if (headerEnd >= 0)
                {
                    var match = System.Text.RegularExpressions.Regex.Match(text[..headerEnd], @"(?im)^content-length:\s*(\d+)");
                    int length = match.Success ? int.Parse(match.Groups[1].Value) : 0;
                    if (received.Count >= headerEnd + 4 + length) return;
                }
                int read = await stream.ReadAsync(buffer, timeout.Token);
                if (read == 0) return;
                received.AddRange(buffer.AsSpan(0, read).ToArray());
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>PS-03: probing at and above the maximum rate never breaks a real send on the same listener.</summary>
    private static async Task SendCoexistenceChecks(Action<bool, string> check)
    {
        string root = Path.Combine(Path.GetTempPath(), "neko-presence-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var receiver = ChatStore.Open(new(Path.Combine(root, "receiver")));
            using var senderStore = ChatStore.Open(new(Path.Combine(root, "sender")));
            var sessions = new ClassroomSessionTable();
            var adapter = new ClassroomEndpointAdapter(new ClassroomStoreSink(receiver), sessions, ["msg.plain", "receipt.read"]);
            adapter.SetReady(true);
            await using var listener = new ClassroomTcpListener(adapter, new() { BindAddress = IPAddress.Loopback, Port = 0 });
            listener.Start();
            using var prober = new ClassroomHelloProber();
            using var http = new HttpClient(ClassroomSender.CreateDefaultHandler()) { Timeout = TimeSpan.FromSeconds(5) };
            var sender = new ClassroomSender(senderStore, http);
            var principal = ClassroomPrincipalKey.ForSourceIp("127.0.0.1");
            ClassroomPreparedSend Prepare(string text)
            {
                var draft = senderStore.GetClassroomDraftState(principal);
                senderStore.SaveClassroomDraft(principal, text, draft.Epoch, draft.Revision + 1);
                var begin = (AttemptStarted)senderStore.BeginClassroomSend(principal, text, draft.Epoch, draft.Revision + 1);
                return senderStore.GetClassroomPreparedSend(begin.MessageId)!;
            }

            for (int i = 0; i < 5; i++)
                check(await prober.ProbeAsync("127.0.0.1", listener.Port, default) == ClassroomProbeOutcome.Online, "probe at max rate " + i);
            check(sessions.Count <= 5, "PS-03 each probe leaves at most one unused session behind");
            var first = Prepare("在線探測同時傳送");
            var sent = await sender.SendPreparedAsync(first, listener.Port, "127.0.0.1", () => true);
            check(sent.Success, "PS-03 send succeeds right after five probes from the same source");

            var probes = Enumerable.Range(0, 4).Select(_ => prober.ProbeAsync("127.0.0.1", listener.Port, default)).ToArray();
            var second = Prepare("探測進行中再傳一則");
            var during = await sender.SendPreparedAsync(second, listener.Port, "127.0.0.1", () => true);
            var outcomes = await Task.WhenAll(probes);
            check(during.Success && outcomes.All(o => o == ClassroomProbeOutcome.Online), "PS-03 a send interleaved with concurrent probes succeeds");
            check(receiver.ListClassroomMessages(principal).Items.Count == 2, "both messages stored exactly once");
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }

    /// <summary>PS-10: going green wakes only that peer's queued items; failed or manual items are untouched.</summary>
    private static void OutboxWakeChecks(Action<bool, string> check)
    {
        string root = Path.Combine(Path.GetTempPath(), "neko-presence-outbox-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var store = ChatStore.Open(new(Path.Combine(root, "data")));
            var online = ClassroomPrincipalKey.ForSourceIp("192.168.90.5");
            var offline = ClassroomPrincipalKey.ForSourceIp("192.168.90.6");
            string Queue(ClassroomPrincipalKey principal, string text)
            {
                var draft = store.GetClassroomDraftState(principal);
                store.SaveClassroomDraft(principal, text, draft.Epoch, draft.Revision + 1);
                return store.EnqueueClassroomMessage(principal, text, draft.Epoch, draft.Revision + 1, 8768);
            }
            void FailRepeatedly(string id, int rounds, bool retryable)
            {
                for (int i = 0; i < rounds; i++)
                {
                    check(store.ClaimOutbox(id, true) is not null, "force claim for backoff setup");
                    var prepared = store.GetClassroomPreparedSend(id)!;
                    store.CompleteClassroomAttempt(id, new FailedOutcome("network_error"), null, prepared.TryCount);
                    store.FinishOutbox(id, false, retryable, "network_error");
                }
            }
            string a = Queue(online, "A");
            string b = Queue(offline, "B");
            FailRepeatedly(a, 5, true);
            FailRepeatedly(b, 5, true);
            check(store.ClaimOutbox(a) is null && store.ClaimOutbox(b) is null, "both items wait in backoff");
            check(store.WakeOutboxTarget("192.168.90.5") == 1, "PS-10 wake touches exactly the green peer's queued item");
            check(store.ClaimOutbox(b) is null, "PS-10 other peers keep their backoff");
            var claimed = store.ClaimOutbox(a);
            check(claimed is not null, "PS-10 the green peer's item is claimable at once");
            var prepared = store.GetClassroomPreparedSend(a)!;
            store.CompleteClassroomAttempt(a, new FailedOutcome("network_error"), null, prepared.TryCount);
            store.FinishOutbox(a, false, false, "rejected");
            check(store.WakeOutboxTarget("192.168.90.5") == 0 && store.ListOutbox().Single(x => x.MessageId == a).State == "failed", "PS-10 a failed (manual) item is never re-sent by going green");
            check(store.WakeOutboxTarget("192.168.90.77") == 0, "wake for a peer with no queue is a no-op");

            // Lost ACK: the attempt is unconfirmed (the peer may already have it) and the outbox row is back in queued with back-off.
            var uncertain = ClassroomPrincipalKey.ForSourceIp("192.168.90.7");
            string c = Queue(uncertain, "C");
            check(store.ClaimOutbox(c, true) is not null, "claim for lost-ACK setup");
            store.FinishOutbox(c, false, true, "lost_ack");
            check(store.ListOutbox().Single(x => x.MessageId == c).State == "queued" && store.ClaimOutbox(c) is null, "lost-ACK item waits on back-off");
            check(store.WakeOutboxTarget("192.168.90.7") == 0 && store.ClaimOutbox(c) is null, "PS-10 going green never fast-tracks an unconfirmed message");

            // PS-08: a removed contact's queued item keeps its back-off (claiming it early would fail it as recipient_changed).
            const string removedIp = "192.168.90.8";
            string Token() => RosterImportPreview.ComputeSnapshotToken(store.GetRosterSnapshot());
            var saved = store.SaveManualRosterEntry(null, new("移除測試", "8", false, removedIp), Token());
            check(saved.Changed, "fixture: roster contact added");
            var rostered = ClassroomPrincipalKey.ForRosterEntry(saved.EntryId!);
            string d = Queue(rostered, "D");
            FailRepeatedly(d, 5, true);
            var removal = store.PreviewRosterDelete(saved.EntryId!);
            check(store.DeleteRosterEntry(saved.EntryId!, removal.SnapshotToken, removal.ToConfirmation()).Changed, "fixture: roster contact removed");
            check(store.WakeOutboxTarget(removedIp) == 0 && store.ListOutbox().Single(x => x.MessageId == d) is { State: "queued", Error: not "recipient_changed" },
                "PS-08 going green never wakes a removed contact's queued item");
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
}
