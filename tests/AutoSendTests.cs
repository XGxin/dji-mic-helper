using System;

internal static class AutoSendTests
{
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("FAIL: " + label);
    }

    static void TestConfigAndRules()
    {
        Check(AutoSendConfig.NormalizeProcessName(@"C:\Program Files\Tencent\WeChat\WeChat.exe") == "WeChat", "strip path and .exe");
        Check(AutoSendConfig.NormalizeProcessName("  feishu.EXE  ") == "feishu", "trim and .EXE");
        Check(AutoSendConfig.NormalizeProcessName("") == "", "empty process");

        var cfg = new AutoSendConfig();
        Check(cfg.Mode == AutoSendMode.AfterDictation, "default mode");
        var wechat = cfg.FindEnabledRule("WECHAT.exe");
        Check(wechat != null && wechat.ShortcutText == "Enter", "default WeChat rule");
        Check(cfg.FindEnabledRule("notepad") == null, "unlisted app blocked");

        cfg.UpsertRule("Feishu", "Ctrl + Enter", true);
        var feishu = cfg.FindEnabledRule("feishu");
        Check(feishu != null && feishu.ShortcutText == "Ctrl + Enter", "per-app Ctrl+Enter override");

        cfg.UpsertRule("Feishu", "Ctrl + Enter", false);
        Check(cfg.FindEnabledRule("Feishu") == null, "disabled rule skipped");

        cfg.UpsertRule("CustomApp.exe", "Alt + S", true);
        string[] serialized = cfg.SerializeRules();
        var roundtrip = AutoSendConfig.DeserializeRules(serialized);
        Check(roundtrip.Count == cfg.Rules.Count, "roundtrip count");
        var restored = new AutoSendConfig { Rules = roundtrip };
        Check(restored.FindEnabledRule("Feishu") == null, "disabled preserved across roundtrip");
        var custom = restored.FindEnabledRule("customapp");
        Check(custom != null && custom.ShortcutText == "Alt + S", "custom rule preserved");

        Check(restored.RemoveRule("CustomApp"), "remove rule");
        Check(restored.FindEnabledRule("CustomApp") == null, "removed rule gone");
    }

    static void TestShortcuts()
    {
        UiLanguage.Select("zh-CN");
        var enter = Shortcut.Parse("Enter");
        Check(enter.Name == "Enter", "Enter display name: " + enter.Name);
        var ctrlEnter = Shortcut.Parse("Ctrl + Enter");
        Check(ctrlEnter.Name == "LCtrl + Enter", "Ctrl+Enter display name: " + ctrlEnter.Name);
        var shiftEnter = Shortcut.Parse("Shift + Enter");
        Check(shiftEnter.Name == "LShift + Enter", "Shift+Enter display name: " + shiftEnter.Name);
        var altS = Shortcut.Parse("Alt + S");
        Check(altS.Name == "LAlt + S", "Alt+S display name: " + altS.Name);
    }

    static void TestGestureRouter()
    {
        var router = new GestureRouter();
        IntPtr w1 = new IntPtr(101);
        IntPtr w2 = new IntPtr(202);

        // Legacy "double-tap" config safely migrates to AfterDictation
        Check(AutoSendConfig.ParseMode("double-tap") == AutoSendMode.AfterDictation, "legacy double-tap migrated");

        // Off mode: always TriggerDictation
        var d = router.OnClick(AutoSendMode.Off, 1000, w1, true, "");
        Check(d.Kind == GestureActionKind.TriggerDictation, "off mode click");

        // AfterDictation: 1st click starts, 2nd click in same whitelisted window triggers dictation + auto-send
        d = router.OnClick(AutoSendMode.AfterDictation, 2000, w1, true, "old");
        Check(d.Kind == GestureActionKind.TriggerDictation && router.IsDictating, "after-dictation start");
        router.UpdateDictationStartText(w1, "before");
        d = router.OnClick(AutoSendMode.AfterDictation, 5500, w1, true, null);
        Check(d.Kind == GestureActionKind.TriggerDictationAndAutoSend && !router.IsDictating, "after-dictation stop & send");
        Check(d.DictationStartText == "before", "preserved start text snapshot");

        // AfterDictation: non-whitelisted window never auto-sends
        d = router.OnClick(AutoSendMode.AfterDictation, 10000, w1, false, "");
        Check(d.Kind == GestureActionKind.TriggerDictation && router.IsDictating, "non-whitelist start");
        d = router.OnClick(AutoSendMode.AfterDictation, 12000, w1, false, "");
        Check(d.Kind == GestureActionKind.TriggerDictation && !router.IsDictating, "non-whitelist stop without send");

        // AfterDictation: window switched mid-dictation -> resets instead of false send
        d = router.OnClick(AutoSendMode.AfterDictation, 20000, w1, true, "");
        Check(router.IsDictating, "window switch start");
        d = router.OnClick(AutoSendMode.AfterDictation, 22000, w2, true, "");
        Check(d.Kind == GestureActionKind.TriggerDictation && router.IsDictating, "window switch resets to new dictation");
        router.Reset();

        // AfterDictation: stale (>120s) -> resets instead of false send
        router.OnClick(AutoSendMode.AfterDictation, 30000, w1, true, "");
        d = router.OnClick(AutoSendMode.AfterDictation, 160000, w1, true, "");
        Check(d.Kind == GestureActionKind.TriggerDictation && router.IsDictating, "stale timeout resets");
        router.Reset();
    }

    static void TestTextCommitTracker()
    {
        // Case 1: Late ASR text arrives after stop, updates twice, then settles for 450ms
        var t1 = new TextCommitTracker(true, "", "", 10, 450, 4000);
        Check(t1.Step(100, "", 10) == CommitStepOutcome.KeepWaiting, "t1 waiting initial");
        Check(t1.Step(300, "你好", 10) == CommitStepOutcome.KeepWaiting, "t1 partial arrived");
        Check(t1.Step(500, "你好世界", 10) == CommitStepOutcome.KeepWaiting, "t1 final arrived");
        Check(t1.Step(850, "你好世界", 10) == CommitStepOutcome.KeepWaiting, "t1 still settling");
        Check(t1.Step(960, "你好世界", 10) == CommitStepOutcome.ReadyToSend && t1.Reason == "text-settled", "t1 settled send");

        // Case 2: Live streaming dictation already put text in box before stop
        var t2 = new TextCommitTracker(true, "", "已经说完这句话", 20, 450, 4000);
        Check(t2.Step(500, "已经说完这句话", 20) == CommitStepOutcome.KeepWaiting, "t2 wait quiet window");
        Check(t2.Step(850, "已经说完这句话", 20) == CommitStepOutcome.ReadyToSend && t2.Reason == "live-dictation-settled", "t2 live settled");

        // Case 3: Empty box until max wait -> skip send
        var t3 = new TextCommitTracker(true, "", "", 30, 450, 1500);
        Check(t3.Step(1000, "", 30) == CommitStepOutcome.KeepWaiting, "t3 waiting");
        Check(t3.Step(1500, "   ", 30) == CommitStepOutcome.SkipEmpty && t3.Reason == "no-text-committed", "t3 skip empty");

        // Case 4: DoubleTap with existing text settles in settleMs
        var t4 = new TextCommitTracker(false, null, "发出去", 40, 450, 4000);
        Check(t4.Step(200, "发出去", 40) == CommitStepOutcome.KeepWaiting, "t4 settling");
        Check(t4.Step(460, "发出去", 40) == CommitStepOutcome.ReadyToSend && t4.Reason == "existing-text-settled", "t4 send");

        // Case 5: Unreadable custom control with clipboard paste injection
        var t5 = new TextCommitTracker(true, null, null, 50, 450, 4000);
        Check(t5.Step(200, null, 50) == CommitStepOutcome.KeepWaiting, "t5 waiting paste");
        Check(t5.Step(350, null, 51) == CommitStepOutcome.KeepWaiting, "t5 paste happened");
        Check(t5.Step(650, null, 51) == CommitStepOutcome.KeepWaiting, "t5 settling after paste");
        Check(t5.Step(810, null, 51) == CommitStepOutcome.ReadyToSend && t5.Reason == "clipboard-settled", "t5 clipboard send");

        // Case 6: Unreadable control without clipboard change -> fallback delay
        var t6 = new TextCommitTracker(true, null, null, 60, 450, 4000);
        Check(t6.Step(500, null, 60) == CommitStepOutcome.KeepWaiting, "t6 fallback waiting");
        Check(t6.Step(950, null, 60) == CommitStepOutcome.ReadyToSend && t6.Reason == "fallback-delay", "t6 fallback send");
    }

    static void Main()
    {
        TestConfigAndRules();
        TestShortcuts();
        TestGestureRouter();
        TestTextCommitTracker();
        Console.WriteLine("AutoSend tests passed.");
    }
}
