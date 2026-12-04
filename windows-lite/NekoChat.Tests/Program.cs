using System.Net;
using System.Text;
using System.Text.Json;
using NekoChat.Core;

if (NekoChat.Tests.PeerAvatarChecks.RunChild(args)) return;
if (await NekoChat.Tests.AttachmentChecks.RunChildAsync(args)) return;
if (NekoChat.Tests.ClassroomKillChecks.RunChild(args)) return;
if (NekoChat.Tests.IdentityRecoveryChecks.RunChild(args)) return;
if (NekoChat.Tests.BackupRestoreChecks.RunChild(args)) return;
if (await NekoChat.Tests.PairingCrashChecks.RunChild(args)) return;
if (await NekoChat.Tests.V2CrashChecks.RunChild(args)) return;
if (await NekoChat.Tests.LegacyMessageChecks.RunChild(args)) return;
if (NekoChat.Tests.StorageReceiveChecks.RunChild(args)) return;
if (NekoChat.Tests.StorageSendChecks.RunChild(args)) return;
if (NekoChat.Tests.StorageHistoryChecks.RunChild(args)) return;
if (NekoChat.Tests.StorageReadChecks.RunChild(args)) return;
if (NekoChat.Tests.StorageRosterChecks.RunChild(args)) return;
if (NekoChat.Tests.StorageLegacyRosterChecks.RunChild(args)) return;
if (NekoChat.Tests.StorageBackupChecks.RunChild(args)) return;
if (args.SequenceEqual(new[] { "--reactions" })) { await ReactionChecks.Run(); await NekoChat.Tests.ReactionPreferenceChecks.Run(); await NekoChat.Tests.TeacherDeviceChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--contacts-ui-seed-check" })) { NekoChat.Tests.ContactsUiSeedChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--blocking" })) { await NekoChat.Tests.BlockingChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--classroom-subnet" })) { NekoChat.Tests.ClassroomSubnetChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--contacts" })) { await NekoChat.Tests.ContactExperienceChecks.Run(); NekoChat.Tests.DefaultClassroomRosterChecks.Run(); NekoChat.Tests.ClassroomSubnetChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--teacher" })) { await NekoChat.Tests.ContactExperienceChecks.Run("TC-"); return; }
if (args.SequenceEqual(new[] { "--receipts" })) { await NekoChat.Tests.ContactExperienceChecks.Run("RR-"); return; }
if (args.SequenceEqual(new[] { "--diag-independent" })) { try { await NekoChat.Tests.DiagnosticIndependentChecks.RunAsync(); } catch (InvalidOperationException e) { Console.Error.WriteLine(e.Message); Environment.Exit(1); } return; }
if (args.SequenceEqual(new[] { "--diagnostic-recovery" })) { NekoChat.Tests.DiagnosticRecoveryChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--diagnostic-journal" })) { await NekoChat.Tests.DiagnosticChecks.RunAsync(); return; }
if (args.SequenceEqual(new[] { "--diagnostics" })) { NekoChat.Tests.DiagnosticRecoveryChecks.Run(); await NekoChat.Tests.DiagnosticChecks.RunAsync(); return; }
if (args.SequenceEqual(new[] { "--storage-backups" })) { NekoChat.Tests.StorageBackupChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--shared-regression-guards" })) { Console.WriteLine($"Shared regression guards: {await RunSharedRegressionGuards()} checks."); return; }
if (args.SequenceEqual(new[] { "--receipt-archived" })) { await NekoChat.Tests.ReceiptServiceChecks.RunArchivedProtocol(); return; }
if (args.SequenceEqual(new[] { "--receipt-privacy" })) { await NekoChat.Tests.ReceiptServiceChecks.RunSharedPrivacy(); return; }
if (args.SequenceEqual(new[] { "--listener-failure-policy" })) { await NekoChat.Tests.ListenerFailurePolicyChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--listener-accept-recovery" })) { await NekoChat.Tests.ListenerAcceptRecoveryChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--classroom-listener" })) { await NekoChat.Tests.ClassroomListenerChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--classroom-inbox" })) { NekoChat.Tests.ClassroomInboxChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--classroom-framing" })) { await NekoChat.Tests.ClassroomFramingChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--classroom-ui-policy" })) { NekoChat.Tests.ClassroomSendUiPolicyChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--attachments" })) { await NekoChat.Tests.AttachmentChecks.RunAsync(); NekoChat.Tests.AttachmentImageProbeChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--attachment-previews" })) { NekoChat.Tests.AttachmentImageProbeChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--classroom-files" })) { await NekoChat.Tests.ClassroomFileChecks.RunAsync(); return; }
if (args.SequenceEqual(new[] { "--teacher-files" })) { NekoChat.Tests.TeacherFileChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--classroom-ux" })) { NekoChat.Tests.ClassroomUxChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--read-through" })) { NekoChat.Tests.ReadThroughChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--outbox" })) { await NekoChat.Tests.OutboxChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--message-recovery" })) { NekoChat.Tests.MessageRecoveryChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--classroom-all" }))
{
    NekoChat.Tests.ReadThroughChecks.Run();
    await NekoChat.Tests.OutboxChecks.Run();
    NekoChat.Tests.MessageRecoveryChecks.Run();
    NekoChat.Tests.ClassroomUxChecks.Run();
    NekoChat.Tests.TeacherFileChecks.Run();
    await NekoChat.Tests.ClassroomFileChecks.RunAsync();
    Console.WriteLine("=== Running all classroom focused test suites (15 suites total) ===");
    try
    {
        Console.WriteLine("[1/15] Running ClassroomAdapterIndependentChecks...");
        await NekoChat.Tests.ClassroomAdapterIndependentChecks.RunAsync();

        Console.WriteLine("[2/15] Running ClassroomSenderIndependentChecks...");
        await NekoChat.Tests.ClassroomSenderIndependentChecks.RunAsync();

        Console.WriteLine("[3/15] Running ClassroomSenderOutcomeIndependentChecks...");
        await NekoChat.Tests.ClassroomSenderOutcomeIndependentChecks.RunAsync();

        Console.WriteLine("[4/15] Running ClassroomSendChecks...");
        await NekoChat.Tests.ClassroomSendChecks.RunAsync();

        Console.WriteLine("[5/15] Running ClassroomEndpointAdapterChecks...");
        await NekoChat.Tests.ClassroomEndpointAdapterChecks.Run();

        Console.WriteLine("[6/15] Running ClassroomStoreSinkTcpChecks...");
        await NekoChat.Tests.ClassroomStoreSinkTcpChecks.RunAsync();

        Console.WriteLine("[7/15] Running ClassroomReceiptChecks...");
        await NekoChat.Tests.ClassroomReceiptChecks.RunAsync();

        Console.WriteLine("[8/15] Running ClassroomStoreChecks...");
        NekoChat.Tests.ClassroomStoreChecks.Run();

        Console.WriteLine("[9/15] Running ClassroomListenerChecks...");
        await NekoChat.Tests.ClassroomListenerChecks.Run();

        Console.WriteLine("[10/15] Running ClassroomFramingChecks...");
        await NekoChat.Tests.ClassroomFramingChecks.Run();

        Console.WriteLine("[11/15] Running StorageBackupChecks...");
        NekoChat.Tests.StorageBackupChecks.Run();

        Console.WriteLine("[12/15] Running ClassroomInboxChecks...");
        NekoChat.Tests.ClassroomInboxChecks.Run();

        Console.WriteLine("[13/15] Running UiTestDataChecks...");
        NekoChat.Tests.UiTestDataChecks.Run();

        Console.WriteLine("[14/15] Running ClassroomSendUiPolicyChecks...");
        NekoChat.Tests.ClassroomSendUiPolicyChecks.Run();

        Console.WriteLine("[15/15] Running AttachmentChecks...");
        await NekoChat.Tests.AttachmentChecks.RunAsync();
        Console.WriteLine("All 15 classroom focused test suites: ALL PASSED.");
    }
    catch (Exception e)
    {
        Console.Error.WriteLine("Classroom test failed: " + e);
        Environment.Exit(1);
    }
    return;
}
if (args.SequenceEqual(new[] { "--classroom-adapter" })) { await NekoChat.Tests.ClassroomEndpointAdapterChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--classroom-sink-tcp" })) { await NekoChat.Tests.ClassroomStoreSinkTcpChecks.RunAsync(); return; }
if (args.SequenceEqual(new[] { "--classroom-store" })) { NekoChat.Tests.ClassroomStoreChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--ui-test-data" })) { NekoChat.Tests.UiTestDataChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--ui-enhancements" })) { NekoChat.Tests.UiEnhancementChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--classroom-send" })) { await NekoChat.Tests.ClassroomSendChecks.RunAsync(); return; }
if (args.SequenceEqual(new[] { "--classroom-receipt" })) { await NekoChat.Tests.ClassroomReceiptChecks.RunAsync(); return; }
if (args.SequenceEqual(new[] { "--classroom-presence" })) { await NekoChat.Tests.ClassroomPresenceChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--classroom-kill" })) { try { await NekoChat.Tests.ClassroomKillChecks.RunAsync(); } catch (InvalidOperationException e) { Console.Error.WriteLine(e.Message); Environment.Exit(1); } return; }
if (args.SequenceEqual(new[] { "--classroom-sender-independent" })) { try { await NekoChat.Tests.ClassroomSenderIndependentChecks.RunAsync(); } catch (InvalidOperationException e) { Console.Error.WriteLine(e.Message); Environment.Exit(1); } return; }
if (args.SequenceEqual(new[] { "--classroom-sender-outcome-independent" })) { try { await NekoChat.Tests.ClassroomSenderOutcomeIndependentChecks.RunAsync(); } catch (InvalidOperationException e) { Console.Error.WriteLine(e.Message); Environment.Exit(1); } return; }
if (args.SequenceEqual(new[] { "--classroom-adapter-independent" })) { try { await NekoChat.Tests.ClassroomAdapterIndependentChecks.RunAsync(); } catch (InvalidOperationException e) { Console.Error.WriteLine(e.Message); Environment.Exit(1); } return; }
if (args.SequenceEqual(new[] { "--archived-superseded" })) { await NekoChat.Tests.ArchivedSupersededChecks.Run(); return; }
if (args.Length == 1 && NekoChat.Tests.ArchivedSupersededChecks.IsFocusedArgument(args[0]))
    Console.WriteLine("archived-superseded: historical signed/P1 regression only; excluded from current classroom acceptance.");
if (args.SequenceEqual(new[] { "--presence-aba-probe" })) { NekoChat.Tests.PresenceChecks.RunAbaProbe(); return; }
if (args.SequenceEqual(new[] { "--v2-vectors" })) { await NekoChat.Tests.V2VectorChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--v2-boundaries" })) { await NekoChat.Tests.V2BoundaryChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--v2-storage-fences" })) { NekoChat.Tests.V2StorageFenceChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--manual-send-cancel" })) { await NekoChat.Tests.V2TcpChecks.RunCancellation(); return; }
if (args.SequenceEqual(new[] { "--v2-tcp" })) { await NekoChat.Tests.V2TcpChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--v2-tcp-crashes" })) { await NekoChat.Tests.V2CrashChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--shared-port" })) { await NekoChat.Tests.SharedPortChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--legacy-messages" })) { await NekoChat.Tests.LegacyMessageChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--presence-wire" })) { await NekoChat.Tests.PresenceWireChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--passive-identity" })) { await NekoChat.Tests.PassiveIdentityChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--pairing-host" })) { await NekoChat.Tests.PairingRosterChecks.RunHost(); return; }
if (args.SequenceEqual(new[] { "--pairing-roster" })) { await NekoChat.Tests.PairingRosterChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--pairing-mitm" })) { await NekoChat.Tests.PairingCrossChecks.RunMitm(); return; }
if (args.SequenceEqual(new[] { "--pairing-crashes" })) { await NekoChat.Tests.PairingCrashChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--pairing-cross" })) { await NekoChat.Tests.PairingCrossChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--pairing-tcp" })) { await NekoChat.Tests.PairingTcpChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--pairing-actors" })) { await NekoChat.Tests.PairingResponderChecks.Run(); await NekoChat.Tests.PairingInitiatorChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--pairing-responder" })) { await NekoChat.Tests.PairingResponderChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--pairing-primitives" })) { NekoChat.Tests.PairingWireChecks.Run(); await NekoChat.Tests.PairingCandidateChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--identity-recovery" })) { await NekoChat.Tests.IdentityRecoveryChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--identity-vault" })) { await NekoChat.Tests.IdentityVaultChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--presence-restart-drain" })) { await NekoChat.Tests.PassiveIdentityChecks.RunRestartDrainChecks(); return; }
if (args.SequenceEqual(new[] { "--v2-store-crashes" })) { await NekoChat.Tests.V2CrashMoreChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--storage-fixes" })) { NekoChat.Tests.StorageFixChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--settings-source" })) { NekoChat.Tests.SettingsSourceChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--inbox-workspace" })) { await NekoChat.Tests.InboxWorkspaceChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--backup-restore" })) { await NekoChat.Tests.BackupRestoreChecks.Run(); return; }
if (args.SequenceEqual(new[] { "--receipt-worker" })) { await NekoChat.Tests.ReceiptServiceChecks.Run(); return; }

int checks=0;
void Check(bool result,string description) {checks++;if(!result)throw new Exception(description);}
void Reject(Action action,string name) {bool rejected=false;try{action();}catch(Exception ex)when(ex is ArgumentException or InvalidDataException or JsonException or InvalidOperationException or FormatException){rejected=true;}Check(rejected,name);}
using(var animation=new NekoChat.Animation.AnimationAssets()) {
    var m=animation.Manifest;Check(m.Coats.SequenceEqual(Appearance.Presets),"animation and appearance preset order agree");
    Check(Math.Abs(m.Times[m.CarryIndex]-.85)<1e-7&&Math.Abs(m.Times[^1]-m.Times[m.CarryIndex]-.4)<1e-7,"native pickup/landing timing preserved");
    foreach(var id in m.Coats) {
        var files=m.Sources.Select(s=>$"lift-{s:D2}.png").Concat(m.Clips.SelectMany(c=>Enumerable.Range(0,c.Value.Count).Select(i=>$"{c.Key}-{i:D3}.png")));
        foreach(var frame in files) {
            using var stream=animation.OpenFrame(id,frame);var header=new byte[24];stream.ReadExactly(header);
            Check(header.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}),"bundled native frame is PNG");
        }
    }
    var player=new NekoChat.Animation.AnimationPlayer(m);player.Press(0);player.Drag(0);player.Tick(.85);
    Check(player.Mode=="carried","native carry transition");player.Release(1);player.Tick(1.4);Check(player.Frame=="lift-35.png","native landing stops at approved frame");
}
string Json(string id)=>File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Coats",id+".json"));
foreach(var id in Appearance.Presets) {
    var a=Appearance.Load(Json(id),Json);Check(a.Preset==id&&a.Parts.Count==16,"full existing coat "+id);
}
using(var file=File.OpenRead(Path.Combine(AppContext.BaseDirectory,"Assets","tuxedo.bin.gz")))
using(var gzip=new System.IO.Compression.GZipStream(file,System.IO.Compression.CompressionMode.Decompress))
using(var bytes=new MemoryStream()) {
    gzip.CopyTo(bytes);var mask=new TuxedoMask(bytes.ToArray());
    using var references=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Assets","tuxedo-reference.json")));
    foreach(var item in references.RootElement.EnumerateArray()) {
        var coverage=mask.Coverage(item.GetProperty("chest").GetBoolean(),item.GetProperty("u").GetDouble(),item.GetProperty("v").GetDouble());
        Check(Math.Abs(coverage-item.GetProperty("expected").GetDouble())<.025,"native tuxedo curved-blaze coverage parity");
    }
    Check(mask.Coverage(false,.5,.82)==1&&mask.Coverage(false,.25,.68)==0,"complete white muzzle and protected dark eye region");
    Reject(()=>new TuxedoMask(new byte[5]),"incomplete tuxedo coverage rejected");
}
var custom=Appearance.Load("""{"version":2,"appearance":{"preset":"white","seed":99,"parts":{"head":{"color":"#aabbcc","pattern":"tabby","patternColor":"#123456"}}}}""",Json);
Check(custom.Seed==99&&custom.Parts["head"].Color=="#AABBCC"&&custom.Parts["tail"].Color=="#F4EFE5","part override and fallback");
Reject(()=>Appearance.Load("""{"version":2,"appearance":{"preset":"white","parts":{"shell":{"color":"#000000"}}}}""",Json),"unknown anatomy");
Reject(()=>Appearance.Load("""{"version":2,"appearance":{"preset":"white","parts":{"head":{"color":"red"}}}}""",Json),"bad color");
Check(Protocol.ValidText(string.Concat(Enumerable.Repeat("🐈",2000))),"Unicode scalar limit");
Check(!Protocol.ValidText(string.Concat(Enumerable.Repeat("🐈",2001))),"Unicode scalar overflow");
Check(!Protocol.ValidText(" \r\n\t"),"whitespace");
foreach(var user in new[]{"../bob","A","a b","a\n","",new string('a',33)})Check(!Protocol.ValidUser(user),"bad user "+user);
var raw=Protocol.Send("bob","下課見 🐈","id_1");using(var doc=JsonDocument.Parse(raw))Check(doc.RootElement.GetProperty("text").GetString()=="下課見 🐈","send encoding");
Reject(()=>Protocol.Send("bob","","id"),"blank send");
Check(Protocol.ParseServer("""{"protocol":"nekochat","version":1,"kind":"chat.message","id":"i","sender":"alice","text":"hello"}""").Sender=="alice","receive chat");
foreach(var kind in new[]{"executeRequest","agent.run","chat.send","paste"})Reject(()=>Protocol.ParseServer($$"""{"protocol":"nekochat","version":1,"kind":"{{kind}}","id":"i"}"""),"remote event rejected");
foreach(var json in new[]{
    """{"protocol":"nekochat","version":1,"kind":"ready","id":"i","user":"alice","action":"paste"}""",
    """{"protocol":"office","version":1,"kind":"ready","id":"i","user":"alice"}""",
    """{"protocol":"nekochat","version":true,"kind":"ready","id":"i","user":"alice"}""",
    """{"protocol":"nekochat","version":1.0,"kind":"ready","id":"i","user":"alice"}""",
    """{"protocol":"nekochat","version":1,"kind":"ready","id":"i","user":"alice","user":"bob"}""",
    """{"protocol":"nekochat","version":2,"kind":"ready","id":"i","user":"alice"}""",
    """{"protocol":"nekochat","version":1,"kind":"error","id":"i","code":"run_shell"}"""
})Reject(()=>Protocol.ParseServer(json),"invalid server packet");
foreach(var url in new[]{"ws://example.com/nekochat/v1/ws","ws://8.8.8.8/nekochat/v1/ws","ws://127.0.0.1/office/ws","wss://u:p@example.com/nekochat/v1/ws","wss://example.com/nekochat/v1/ws?token=secret","https://example.com/nekochat/v1/ws"})
    Reject(()=>RelayConnection.ValidateEndpoint(url,true),"endpoint restrictions");
Reject(()=>RelayConnection.ValidateEndpoint("ws://192.168.1.5/nekochat/v1/ws",false),"VPS needs WSS");
Check(RelayConnection.ValidateEndpoint("ws://192.168.1.5/nekochat/v1/ws",true).Scheme=="ws","explicit private LAN");
Check(RelayConnection.ValidateEndpoint("wss://example.com/nekochat/v1/ws",false).Scheme=="wss","public WSS");

if(args.Length==2&&args[0]=="--live") {
    var port=args[1];await using var alice=new RelayConnection();await using var bob=new RelayConnection();
    using var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(20));
    var url=RelayConnection.ValidateEndpoint($"ws://127.0.0.1:{port}/nekochat/v1/ws",true);
    await alice.ConnectAsync(url,"alice","test-only-alice-not-a-real-credential",cancel.Token);
    await bob.ConnectAsync(url,"bob","test-only-bob-not-a-real-credential",cancel.Token);
    var ar=new TaskCompletionSource();var br=new TaskCompletionSource();var received=new TaskCompletionSource<ChatEvent>();var ack=new TaskCompletionSource<ChatEvent>();
    var at=alice.ReceiveAsync(e=>{if(e.Kind=="ready")ar.TrySetResult();if(e.Kind=="chat.ack")ack.TrySetResult(e);},cancel.Token);
    var bt=bob.ReceiveAsync(e=>{if(e.Kind=="ready")br.TrySetResult();if(e.Kind=="chat.message")received.TrySetResult(e);},cancel.Token);
    await Task.WhenAll(ar.Task,br.Task).WaitAsync(cancel.Token);
    await alice.SendAsync("bob","C# ↔ FastAPI 🐈","dotnet_live",cancel.Token);
    Check((await received.Task.WaitAsync(cancel.Token)).Text=="C# ↔ FastAPI 🐈","C# real Relay delivery");
    Check((await ack.Task.WaitAsync(cancel.Token)).Status=="delivered","C# live ack");
    cancel.Cancel();try{await Task.WhenAll(at,bt);}catch(OperationCanceledException){}
}
checks += await NekoChat.Tests.UpdateDownloadChecks.Run();
checks += NekoChat.Tests.UpdateProcessWaitChecks.Run();
checks += InstallationChecks.Run();
checks += await ClassroomChecks.Run();
checks += await ClassroomGroupChecks.Run();

// UpdateChecker behavioral checks
Check(SemVersion.TryParse("0.1.0-beta.2", out var liteV1) && liteV1.Major == 0 && liteV1.Minor == 1 && liteV1.Patch == 0 && liteV1.Prerelease == "beta.2", "NekoChat SemVersion prerelease");
Check(SemVersion.Parse("0.1.0-beta.3").CompareTo(SemVersion.Parse("0.1.0-beta.2")) > 0, "beta.3 newer than beta.2");
Check(SemVersion.Parse("0.1.0").CompareTo(SemVersion.Parse("0.1.0-beta.3")) > 0, "0.1.0 release newer than prerelease");
var sampleReleaseJson = """
[
  {
    "tag_name": "v0.1.0-beta.4",
    "name": "Neighbor Beta 4",
    "draft": false
  },
  {
    "tag_name": "nekochat-lite-v0.1.0-beta.3",
    "name": "NekoChat Lite Beta 3",
    "draft": false,
    "html_url": "https://example.com/lite-b3",
    "assets": [{"name": "NekoChat-Setup-win-x64.exe", "browser_download_url": "https://example.com/dl.exe"}]
  }
]
""";
using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(sampleReleaseJson))) {
    var liteRes = UpdateChecker.ParseReleases(stream, SemVersion.Parse("0.1.0-beta.2"), "nekochat-lite-v");
    Check(liteRes.Success && liteRes.HasUpdate && liteRes.LatestVersion == "0.1.0-beta.3", "Lite detected update");
    Check(liteRes.DownloadUrl == "https://example.com/dl.exe", "Lite download url extracted");
}
using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(sampleReleaseJson))) {
    var noRes = UpdateChecker.ParseReleases(stream, SemVersion.Parse("0.1.0-beta.3"), "nekochat-lite-v");
    Check(noRes.Success && !noRes.HasUpdate, "Lite no update when current");
}
Reject(() => DirectLanMessaging.SendDirectAsync("8.8.8.8", "bad").GetAwaiter().GetResult(), "public IP rejected");
Reject(() => DirectLanMessaging.SendDirectAsync("127.0.0.1", "   ").GetAwaiter().GetResult(), "empty message rejected");
checks += await DirectMessagingChecks.Run();
checks += await ReactionChecks.Run();
checks += NekoChat.Tests.AttachmentImageProbeChecks.Run();
checks += await NekoChat.Tests.ReactionPreferenceChecks.Run();
checks += await NekoChat.Tests.TeacherDeviceChecks.Run();
checks += NekoChat.Tests.MessageFormattingChecks.Run();
checks += NekoChat.Tests.UiEnhancementChecks.Run();
checks += NekoChat.Tests.RosterCsvChecks.Run();
checks += NekoChat.Tests.RosterImportChecks.Run();
checks += await NekoChat.Tests.ClassroomFileChecks.RunAsync();
checks += NekoChat.Tests.StorageFoundationChecks.Run();
checks += await NekoChat.Tests.StorageReceiveChecks.Run();
checks += await NekoChat.Tests.StorageSendChecks.Run();
checks += await NekoChat.Tests.StorageHistoryChecks.Run();
checks += NekoChat.Tests.StorageTombstoneChecks.Run();
checks += await NekoChat.Tests.StorageReadChecks.Run();
checks += NekoChat.Tests.DiagnosticRecoveryChecks.Run();
checks += await NekoChat.Tests.DiagnosticChecks.RunAsync();
checks += await NekoChat.Tests.StorageRosterChecks.Run();
checks += await NekoChat.Tests.StorageLegacyRosterChecks.Run();
checks += await NekoChat.Tests.ClassroomRosterChecks.Run();
checks += NekoChat.Tests.DefaultClassroomRosterChecks.Run();
checks += NekoChat.Tests.ClassroomSubnetChecks.Run();
checks += NekoChat.Tests.ClassroomStoreChecks.Run();
checks += NekoChat.Tests.ClassroomInboxChecks.Run();
checks += NekoChat.Tests.StorageBackupChecks.Run();
checks += await NekoChat.Tests.BackupRestoreChecks.Run();
checks += await NekoChat.Tests.LegacyMessageChecks.Run();
checks += NekoChat.Tests.SettingsSourceChecks.Run();
checks += await NekoChat.Tests.InboxWorkspaceChecks.Run();
checks += NekoChat.Tests.StorageFixChecks.Run();
checks += await NekoChat.Tests.Limit64kChecks.Run();
checks += await NekoChat.Tests.ClassroomFramingChecks.Run();
checks += await NekoChat.Tests.ClassroomListenerChecks.Run();
checks += await NekoChat.Tests.ClassroomPresenceChecks.Run();
checks += await NekoChat.Tests.ListenerAcceptRecoveryChecks.Run();
checks += await NekoChat.Tests.ListenerFailurePolicyChecks.Run();
checks += await NekoChat.Tests.ClassroomWireVectorChecks.Run();
// M1: shared storage/security, presence and D-10 guards remain mandatory even when their fixtures use signed V2.
checks += await RunSharedRegressionGuards();
Console.WriteLine($"NekoChat core: {checks} behavior checks passed.");

Console.WriteLine("Current/shared includes M1 storage, presence and privacy regression guards (some signed fixtures); archived superseded flows are counted separately. Classroom runtime acceptance remains a separate gate.");
if (args.SequenceEqual(new[] { "--all-with-archived" })) await NekoChat.Tests.ArchivedSupersededChecks.Run();

static async Task<int> RunSharedRegressionGuards()
{
    int checks = 0;
    checks += await NekoChat.Tests.PresenceChecks.Run();
    checks += NekoChat.Tests.PresenceChecks.RunAbaProbe();
    checks += await NekoChat.Tests.SecurityRevisionChecks.Run();
    checks += await NekoChat.Tests.V2BoundaryChecks.Run();
    checks += NekoChat.Tests.V2StorageFenceChecks.Run();
    checks += await NekoChat.Tests.PresenceWireChecks.Run();
    checks += await NekoChat.Tests.ReceiptServiceChecks.RunSharedPrivacy();
    checks += await NekoChat.Tests.PassiveIdentityChecks.RunRestartDrainChecks();
    return checks;
}
