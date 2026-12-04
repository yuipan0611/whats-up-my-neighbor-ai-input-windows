using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using NekoChat.Core.Classroom.Transport;
using NekoChat.Core.Classroom.Wire;

namespace NekoChat.Core.Presence;

/// <summary>Result class of one classroom presence probe (spec PS-01). Only <see cref="Online"/> and <see cref="Legacy"/> count as online.</summary>
public enum ClassroomProbeOutcome { Online, Legacy, Foreign, Refused, Timeout, Reset, Failed }

public interface IClassroomPresenceProber
{
    Task<ClassroomProbeOutcome> ProbeAsync(string ip, int port, CancellationToken cancellation);
}

public sealed record ClassroomProbeTicket(long Id, string Ip);

/// <summary>
/// Green/grey presence by roster IP (spec D-38, PS-04/PS-05/PS-06). Pure scheduling and state; no I/O.
/// Not thread-safe: <see cref="ClassroomPresenceService"/> serializes every call.
/// </summary>
public sealed class ClassroomPresenceController
{
    public static readonly TimeSpan SelectedInterval = TimeSpan.FromSeconds(15), VisibleInterval = TimeSpan.FromSeconds(30), SlowInterval = TimeSpan.FromSeconds(120);
    public static readonly TimeSpan SelectedTtl = TimeSpan.FromSeconds(45), VisibleTtl = TimeSpan.FromSeconds(90), FirstShowSpread = TimeSpan.FromSeconds(10);
    public const int FailuresBeforeSlow = 3, MaxTracked = 1024;

    private sealed class Row
    {
        internal long? LastSuccess;
        internal int Failures;
        internal long NextDue;
        internal long? Ticket;
    }

    private readonly Dictionary<string, Row> _rows = new(StringComparer.Ordinal);
    private readonly TimeProvider _clock;
    private readonly Func<double> _random;
    private HashSet<string> _visible = new(StringComparer.Ordinal);
    private HashSet<string> _excluded = new(StringComparer.Ordinal);
    private string? _current;
    private bool _active, _everShown;
    private long _tickets;

    public ClassroomPresenceController(TimeProvider? clock = null, Func<double>? random = null)
    {
        _clock = clock ?? TimeProvider.System;
        _random = random ?? Random.Shared.NextDouble;
    }

    public bool Active => _active;

    /// <summary>
    /// PS-08: addresses of removed or blocked contacts (that have no active row). They are never probed or turned green by
    /// passive traffic, and their cached state is forgotten, so re-adding a contact starts grey. Unknown addresses stay allowed:
    /// an automatic contact created by its first message turns green from that message.
    /// </summary>
    public void SetExcluded(IEnumerable<string> ips)
    {
        ArgumentNullException.ThrowIfNull(ips);
        _excluded = ips.Where(ValidIp).ToHashSet(StringComparer.Ordinal);
        foreach (string ip in _rows.Keys.Where(_excluded.Contains).ToArray()) _rows.Remove(ip);
        _visible.ExceptWith(_excluded);
        if (_current is not null && _excluded.Contains(_current)) _current = null;
    }

    /// <summary>Excludes one address at once (right after a remove/block commits), ahead of the next full <see cref="SetExcluded"/>.</summary>
    public void Exclude(string ip)
    {
        if (!ValidIp(ip)) return;
        _excluded.Add(ip);
        _rows.Remove(ip);
        _visible.Remove(ip);
        if (_current == ip) _current = null;
    }

    private bool Eligible(string ip) => !_excluded.Contains(ip);

    /// <summary>Only an IPv4 address in canonical dotted form is tracked; anything else is ignored.</summary>
    public static bool ValidIp(string? ip) =>
        ip is not null && IPAddress.TryParse(ip, out var address) && address.AddressFamily == AddressFamily.InterNetwork && address.ToString() == ip;

    /// <summary>PS-06: probe only the selected conversation and visible rows while the chat window is shown.</summary>
    public void SetView(bool active, IEnumerable<string> visibleIps, string? currentIp)
    {
        ArgumentNullException.ThrowIfNull(visibleIps);
        if (!ValidIp(currentIp) || !Eligible(currentIp!)) currentIp = null;
        var visible = visibleIps.Where(ip => ValidIp(ip) && Eligible(ip)).ToHashSet(StringComparer.Ordinal);
        if (currentIp is not null) visible.Add(currentIp);
        long now = _clock.GetTimestamp();
        bool firstShow = active && !_everShown;
        _everShown |= active;
        foreach (string ip in visible)
        {
            var row = Get(ip, now);
            bool newlyActive = active && (!_active || !_visible.Contains(ip) || (ip == currentIp) != (ip == _current));
            if (!newlyActive) continue;
            // PS-06: scrolling or reselecting a contact that already failed three times keeps its 120s back-off.
            if (row.Failures >= FailuresBeforeSlow && row.NextDue > now) continue;
            bool selected = ip == currentIp;
            if (row.LastSuccess is { } seen && Elapsed(seen, now) < Interval(selected))
                row.NextDue = seen + Ticks(Interval(selected));
            else
                row.NextDue = now + Ticks(firstShow && !selected ? FirstShowSpread * Clamp(_random()) : TimeSpan.Zero);
        }
        _active = active; _visible = visible; _current = currentIp;
        Trim();
    }

    /// <summary>Starts at most <paramref name="slots"/> due probes, selected conversation first.</summary>
    public IReadOnlyList<ClassroomProbeTicket> TakeDue(int slots)
    {
        if (!_active || slots <= 0) return [];
        long now = _clock.GetTimestamp();
        var started = new List<ClassroomProbeTicket>();
        foreach (string ip in _visible.OrderBy(ip => ip == _current ? 0 : 1).ThenBy(ip => _rows[ip].NextDue).ThenBy(ip => ip, StringComparer.Ordinal))
        {
            if (started.Count >= slots) break;
            var row = _rows[ip];
            if (row.Ticket is not null || row.NextDue > now) continue;
            long id = ++_tickets;
            row.Ticket = id;
            started.Add(new(id, ip));
        }
        return started;
    }

    /// <summary>Applies a probe result. Returns true only for a grey-to-green transition (PS-10). Stale tickets are ignored.</summary>
    public bool Complete(ClassroomProbeTicket ticket, ClassroomProbeOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        if (!_rows.TryGetValue(ticket.Ip, out var row) || row.Ticket != ticket.Id) return false;
        row.Ticket = null;
        long now = _clock.GetTimestamp();
        bool wasOnline = IsOnline(ticket.Ip, row, now);
        bool selected = ticket.Ip == _current;
        if (outcome is ClassroomProbeOutcome.Online or ClassroomProbeOutcome.Legacy)
        {
            row.LastSuccess = now; row.Failures = 0;
            row.NextDue = now + Ticks(Jitter(Interval(selected)));
            return !wasOnline;
        }
        row.Failures++;
        row.NextDue = now + Ticks(row.Failures >= FailuresBeforeSlow ? SlowInterval : Jitter(Interval(selected)));
        return false;
    }

    /// <summary>PS-05: the peer reached us (or our own send hello succeeded), so it is online now. Returns true on grey-to-green.</summary>
    public bool ObserveSuccess(string ip)
    {
        if (!ValidIp(ip) || !Eligible(ip)) return false;
        long now = _clock.GetTimestamp();
        var row = Get(ip, now);
        bool wasOnline = IsOnline(ip, row, now), wasSlow = row.Failures >= FailuresBeforeSlow;
        row.LastSuccess = now; row.Failures = 0;
        long next = now + Ticks(Jitter(Interval(ip == _current)));
        // PS-05: passive evidence only postpones the next probe; it replaces a slow (120s) back-off so a peer that is still
        // online is re-checked before its TTL ends.
        if (row.Ticket is null && (wasSlow || row.NextDue < next)) row.NextDue = next;
        Trim();
        return !wasOnline;
    }

    /// <summary>After sleep/resume every earlier answer is stale: everyone turns grey and visible rows are probed again.</summary>
    public void Reset()
    {
        long now = _clock.GetTimestamp();
        foreach (var row in _rows.Values) { row.LastSuccess = null; row.Failures = 0; row.Ticket = null; row.NextDue = now; }
    }

    public bool IsOnline(string? ip) => ip is not null && _rows.TryGetValue(ip, out var row) && IsOnline(ip, row, _clock.GetTimestamp());

    public IReadOnlySet<string> OnlineIps()
    {
        long now = _clock.GetTimestamp();
        return _rows.Where(pair => IsOnline(pair.Key, pair.Value, now)).Select(pair => pair.Key).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>PS-04: green until the TTL since the last success passes; a single failed probe inside the TTL does not turn it grey.</summary>
    private bool IsOnline(string ip, Row row, long now) =>
        row.LastSuccess is { } seen && Elapsed(seen, now) < (ip == _current ? SelectedTtl : VisibleTtl);

    private Row Get(string ip, long now)
    {
        if (!_rows.TryGetValue(ip, out var row)) _rows[ip] = row = new Row { NextDue = now };
        return row;
    }

    private void Trim()
    {
        if (_rows.Count <= MaxTracked) return;
        foreach (string ip in _rows.Where(pair => !_visible.Contains(pair.Key) && pair.Value.Ticket is null)
                     .OrderBy(pair => pair.Value.LastSuccess ?? long.MinValue).Select(pair => pair.Key).Take(_rows.Count - MaxTracked).ToArray())
            _rows.Remove(ip);
    }

    private static TimeSpan Interval(bool selected) => selected ? SelectedInterval : VisibleInterval;
    private TimeSpan Jitter(TimeSpan interval) => interval * (0.8 + 0.4 * Clamp(_random()));
    private static double Clamp(double value) => double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0.5;
    private long Ticks(TimeSpan span) => (long)(span.TotalSeconds * _clock.TimestampFrequency);
    private TimeSpan Elapsed(long start, long now) => _clock.GetElapsedTime(start, now);
}

/// <summary>
/// PS-01/PS-02: sends the same bytes as the send flow's <c>classroom.hello</c> and only reads the answer.
/// The issued session is discarded, never consumed (PS-03).
/// </summary>
public sealed class ClassroomHelloProber : IClassroomPresenceProber, IDisposable
{
    public static readonly TimeSpan Deadline = TimeSpan.FromSeconds(2);
    private readonly HttpClient _http;

    public ClassroomHelloProber(HttpMessageHandler? handler = null)
    {
        _http = new HttpClient(handler ?? CreateHandler(), disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
    }

    private static SocketsHttpHandler CreateHandler()
    {
        var handler = ClassroomSender.CreateDefaultHandler();
        handler.ConnectTimeout = Deadline;
        return handler;
    }

    public async Task<ClassroomProbeOutcome> ProbeAsync(string ip, int port, CancellationToken cancellation)
    {
        if (!ClassroomPresenceController.ValidIp(ip) || port is < 1 or > 65535) return ClassroomProbeOutcome.Failed;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(Deadline);
        string nonce = ClassroomPacketWriter.NewToken();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"http://{ip}:{port}{ClassroomWire.PathPrefix}hello");
        request.Headers.ConnectionClose = true;
        request.Content = new ByteArrayContent(ClassroomPacketWriter.HelloRequest(nonce));
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        try
        {
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
            byte[]? body = await ReadBoundedAsync(response.Content, ClassroomWire.ControlBodyMaxBytes, deadline.Token).ConfigureAwait(false);
            if (body is null) return ClassroomProbeOutcome.Foreign;
            int status = (int)response.StatusCode;
            // CM-14: only this exact body identifies an older NekoChat (the send flow's legacy route).
            if (status == 400 && body.AsSpan().SequenceEqual(ClassroomSender.ExactLegacyBody)) return ClassroomProbeOutcome.Legacy;
            if (status != 200) return ClassroomProbeOutcome.Foreign;
            if (!request.Options.TryGetValue(ClassroomSender.LocalEndpointOptionKey, out var ownIp) || string.IsNullOrWhiteSpace(ownIp)) return ClassroomProbeOutcome.Failed;
            var result = ClassroomResponseValidator.Validate(ClassroomResponseKind.HelloOk, 200, body,
                new ClassroomResponseContext(ip, ownIp, new ClassroomSentRequest(nonce, "", "", null, ""), "msg.plain"));
            return result.Ok && result.Hello is not null ? ClassroomProbeOutcome.Online : ClassroomProbeOutcome.Foreign;
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { return ClassroomProbeOutcome.Timeout; }
        catch (HttpRequestException error) { return Classify(error); }
        catch (IOException) { return ClassroomProbeOutcome.Reset; }
    }

    private static ClassroomProbeOutcome Classify(HttpRequestException error)
    {
        for (Exception? inner = error; inner is not null; inner = inner.InnerException)
        {
            if (inner is SocketException socket)
                return socket.SocketErrorCode switch
                {
                    SocketError.ConnectionRefused => ClassroomProbeOutcome.Refused,
                    SocketError.ConnectionReset or SocketError.ConnectionAborted => ClassroomProbeOutcome.Reset,
                    SocketError.TimedOut => ClassroomProbeOutcome.Timeout,
                    _ => ClassroomProbeOutcome.Failed
                };
            if (inner is IOException) return ClassroomProbeOutcome.Reset;
        }
        return error.HttpRequestError == HttpRequestError.InvalidResponse ? ClassroomProbeOutcome.Foreign : ClassroomProbeOutcome.Failed;
    }

    private static async Task<byte[]?> ReadBoundedAsync(HttpContent content, int limit, CancellationToken cancellation)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
        var buffer = new byte[limit + 1];
        int total = 0, read;
        while (total < buffer.Length && (read = await stream.ReadAsync(buffer.AsMemory(total), cancellation).ConfigureAwait(false)) > 0) total += read;
        return total > limit ? null : buffer[..total];
    }

    public void Dispose() => _http.Dispose();
}

/// <summary>
/// Drives <see cref="ClassroomPresenceController"/> with real probes. Raises <see cref="StateChanged"/> when the set of green IPs changes and
/// <see cref="CameOnline"/> on each grey-to-green transition. Per-probe results are only counted (PS-15), never journaled.
/// </summary>
public sealed class ClassroomPresenceService : IAsyncDisposable
{
    public const int MaxInFlight = 4;
    private readonly object _gate = new();
    private readonly ClassroomPresenceController _controller;
    private readonly IClassroomPresenceProber _prober;
    private readonly TimeProvider _clock;
    private readonly int _port;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly HashSet<Task> _running = [];
    private readonly long[] _counts = new long[Enum.GetValues<ClassroomProbeOutcome>().Length];
    private IReadOnlySet<string> _published = new HashSet<string>(StringComparer.Ordinal);
    private Task _loop = Task.CompletedTask;
    private Task? _disposal;
    private bool _started, _stopping;
    private int _maxObservedInFlight;

    public event Action? StateChanged;
    public event Action<string>? CameOnline;
    public TimeSpan TickInterval { get; init; } = TimeSpan.FromMilliseconds(250);

    public ClassroomPresenceService(IClassroomPresenceProber prober, int port = DirectLanMessaging.DefaultPort, TimeProvider? clock = null, Func<double>? random = null)
    {
        ArgumentNullException.ThrowIfNull(prober);
        if (port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        _prober = prober; _port = port; _clock = clock ?? TimeProvider.System; _controller = new(_clock, random);
    }

    public void Start()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_stopping, this);
            if (_started) return;
            _started = true;
            _loop = Task.Run(LoopAsync);
        }
    }

    public void SetView(bool active, IEnumerable<string> visibleIps, string? currentIp)
    {
        lock (_gate) { if (_stopping) return; _controller.SetView(active, visibleIps, currentIp); }
        Tick();
    }

    /// <summary>PS-08: forget one peer as soon as its removal or block commits.</summary>
    public void Exclude(string ip)
    {
        lock (_gate) { if (_stopping) return; _controller.Exclude(ip); }
        Publish();
    }

    /// <summary>PS-08: removed or blocked peers are ignored and forgotten.</summary>
    public void SetExcluded(IEnumerable<string> ips)
    {
        lock (_gate) { if (_stopping) return; _controller.SetExcluded(ips); }
        Publish();
    }

    public void ObserveSuccess(string ip)
    {
        bool cameOnline;
        lock (_gate) { if (_stopping) return; cameOnline = _controller.ObserveSuccess(ip); }
        if (cameOnline) Raise(CameOnline, ip);
        Publish();
    }

    public void ResetAfterResume()
    {
        lock (_gate) { if (_stopping) return; _controller.Reset(); }
        Publish(); Tick();
    }

    public bool IsOnline(string? ip) { lock (_gate) return _controller.IsOnline(ip); }
    public long Count(ClassroomProbeOutcome outcome) => Interlocked.Read(ref _counts[(int)outcome]);
    public int InFlight { get { lock (_gate) return _running.Count; } }
    /// <summary>Largest number of probes that were in flight at once since start (PS-02 test evidence).</summary>
    public int MaxObservedInFlight => Volatile.Read(ref _maxObservedInFlight);

    private async Task LoopAsync()
    {
        try
        {
            while (!_lifetime.IsCancellationRequested)
            {
                Tick(); Publish();
                await Task.Delay(TickInterval, _clock, _lifetime.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
    }

    private void Tick()
    {
        lock (_gate)
        {
            if (_stopping || !_started) return;
            foreach (var ticket in _controller.TakeDue(MaxInFlight - _running.Count))
            {
                Task? work = null;
                work = Task.Run(async () =>
                {
                    try { await ProbeAsync(ticket).ConfigureAwait(false); }
                    finally { lock (_gate) _running.Remove(work!); }
                });
                _running.Add(work);
                if (_running.Count > _maxObservedInFlight) Volatile.Write(ref _maxObservedInFlight, _running.Count);
            }
        }
    }

    private async Task ProbeAsync(ClassroomProbeTicket ticket)
    {
        ClassroomProbeOutcome outcome;
        try { outcome = await _prober.ProbeAsync(ticket.Ip, _port, _lifetime.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { return; }
        catch (Exception) { outcome = ClassroomProbeOutcome.Failed; }
        Interlocked.Increment(ref _counts[(int)outcome]);
        bool cameOnline;
        lock (_gate) { if (_stopping) return; cameOnline = _controller.Complete(ticket, outcome); }
        if (cameOnline) Raise(CameOnline, ticket.Ip);
        Publish();
    }

    private void Publish()
    {
        lock (_gate)
        {
            if (_stopping) return;
            var online = _controller.OnlineIps();
            if (online.SetEquals(_published)) return;
            _published = online;
        }
        try { StateChanged?.Invoke(); } catch (Exception) { /* a UI observer must not stop presence */ }
    }

    private static void Raise(Action<string>? handler, string ip)
    {
        try { handler?.Invoke(ip); } catch (Exception) { /* waking outbox/receipts is best effort */ }
    }

    /// <summary>Every caller, including a concurrent second one, returns only after probes and their callbacks have finished.</summary>
    public ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            if (_disposal is null)
            {
                _stopping = true;
                var running = _running.ToArray();
                // Run off the caller's context: OnExit waits synchronously on the WPF dispatcher.
                _disposal = Task.Run(() => DisposeCoreAsync(running));
            }
            return new ValueTask(_disposal);
        }
    }

    private async Task DisposeCoreAsync(Task[] running)
    {
        await _lifetime.CancelAsync().ConfigureAwait(false);
        try { await _loop.ConfigureAwait(false); } catch (OperationCanceledException) { }
        try { await Task.WhenAll(running).ConfigureAwait(false); } catch (Exception) { }
        _lifetime.Dispose();
    }
}
