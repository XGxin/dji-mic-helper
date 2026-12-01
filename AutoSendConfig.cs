using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Win32;

internal enum AutoSendMode
{
    Off = 0,
    AfterDictation = 1
}

internal sealed class AppSendRule
{
    internal string ProcessName;
    internal string ShortcutText;
    internal bool Enabled;

    internal AppSendRule(string processName, string shortcutText, bool enabled)
    {
        ProcessName = AutoSendConfig.NormalizeProcessName(processName);
        ShortcutText = String.IsNullOrWhiteSpace(shortcutText) ? "Enter" : shortcutText.Trim();
        Enabled = enabled;
    }

    internal AppSendRule Clone()
    {
        return new AppSendRule(ProcessName, ShortcutText, Enabled);
    }
}

internal sealed class AutoSendConfig
{
    internal const int DefaultDoubleTapWindowMs = 900;
    internal const int DefaultTextSettleMs = 450;
    internal const int DefaultMaxWaitMs = 4000;
    internal const int MinDoubleTapWindowMs = 350;
    internal const int MaxDoubleTapWindowMs = 2000;
    internal const int MinTextSettleMs = 150;
    internal const int MaxTextSettleMs = 2000;
    internal const int MinMaxWaitMs = 800;
    internal const int MaxMaxWaitMs = 10000;

    internal static readonly string[] ShortcutPresets = new string[] {
        "Enter",
        "Ctrl + Enter",
        "Shift + Enter",
        "Alt + S"
    };

    internal AutoSendMode Mode = AutoSendMode.AfterDictation;
    internal int DoubleTapWindowMs = DefaultDoubleTapWindowMs;
    internal int TextSettleMs = DefaultTextSettleMs;
    internal int MaxWaitMs = DefaultMaxWaitMs;
    internal List<AppSendRule> Rules = DefaultRules();

    internal static List<AppSendRule> DefaultRules()
    {
        return new List<AppSendRule> {
            new AppSendRule("WeChat", "Enter", true),
            new AppSendRule("Weixin", "Enter", true),
            new AppSendRule("Feishu", "Enter", true),
            new AppSendRule("Lark", "Enter", true),
            new AppSendRule("DingTalk", "Enter", true),
            new AppSendRule("QQ", "Enter", true),
            new AppSendRule("Telegram", "Enter", true),
            new AppSendRule("Slack", "Enter", true),
            new AppSendRule("Discord", "Enter", true)
        };
    }

    internal static string NormalizeProcessName(string raw)
    {
        if (String.IsNullOrWhiteSpace(raw)) return "";
        string name = raw.Trim();
        int slash = name.LastIndexOfAny(new char[] { '\\', '/' });
        if (slash >= 0 && slash + 1 < name.Length) name = name.Substring(slash + 1);
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            name = name.Substring(0, name.Length - 4);
        return name.Trim();
    }

    internal static int Clamp(int value, int min, int max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }

    internal static AutoSendMode ParseMode(string text)
    {
        if (String.Equals(text, "off", StringComparison.OrdinalIgnoreCase)) return AutoSendMode.Off;
        // Legacy "double-tap" is migrated to AfterDictation because DJI Mic Mini 2
        // hardware uses double-press on the pairing button to switch Bluetooth/RX mode.
        return AutoSendMode.AfterDictation;
    }

    internal static string FormatMode(AutoSendMode mode)
    {
        return mode == AutoSendMode.Off ? "off" : "after-dictation";
    }

    internal AppSendRule FindEnabledRule(string processName)
    {
        string normalized = NormalizeProcessName(processName);
        if (normalized.Length == 0) return null;
        for (int i = 0; i < Rules.Count; i++)
        {
            var rule = Rules[i];
            if (rule.Enabled && String.Equals(rule.ProcessName, normalized, StringComparison.OrdinalIgnoreCase))
                return rule;
        }
        return null;
    }

    internal bool UpsertRule(string processName, string shortcutText, bool enabled)
    {
        string normalized = NormalizeProcessName(processName);
        if (normalized.Length == 0) return false;
        string cleanShortcut = String.IsNullOrWhiteSpace(shortcutText) ? "Enter" : shortcutText.Trim();
        for (int i = 0; i < Rules.Count; i++)
        {
            if (String.Equals(Rules[i].ProcessName, normalized, StringComparison.OrdinalIgnoreCase))
            {
                Rules[i].ProcessName = normalized;
                Rules[i].ShortcutText = cleanShortcut;
                Rules[i].Enabled = enabled;
                return true;
            }
        }
        Rules.Add(new AppSendRule(normalized, cleanShortcut, enabled));
        return true;
    }

    internal bool RemoveRule(string processName)
    {
        string normalized = NormalizeProcessName(processName);
        for (int i = 0; i < Rules.Count; i++)
        {
            if (String.Equals(Rules[i].ProcessName, normalized, StringComparison.OrdinalIgnoreCase))
            {
                Rules.RemoveAt(i);
                return true;
            }
        }
        return false;
    }

    internal string[] SerializeRules()
    {
        var lines = new List<string>(Rules.Count);
        for (int i = 0; i < Rules.Count; i++)
        {
            var r = Rules[i];
            if (String.IsNullOrEmpty(r.ProcessName)) continue;
            string proc = r.ProcessName.Replace("|", "");
            string keys = (r.ShortcutText ?? "Enter").Replace("|", "");
            lines.Add((r.Enabled ? "1" : "0") + "|" + proc + "|" + keys);
        }
        return lines.ToArray();
    }

    internal static List<AppSendRule> DeserializeRules(string[] lines)
    {
        var list = new List<AppSendRule>();
        if (lines == null) return list;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            if (String.IsNullOrWhiteSpace(line)) continue;
            string[] parts = line.Split('|');
            if (parts.Length < 3) continue;
            bool enabled = parts[0].Trim() != "0";
            string proc = NormalizeProcessName(parts[1]);
            string keys = parts[2].Trim();
            if (proc.Length == 0 || keys.Length == 0) continue;
            if (!seen.Add(proc)) continue;
            list.Add(new AppSendRule(proc, keys, enabled));
        }
        return list;
    }

    internal static AutoSendConfig Load()
    {
        var config = new AutoSendConfig();
        using (var opt = Registry.CurrentUser.OpenSubKey(UiLanguage.Options))
        {
            if (opt == null) return config;
            var mode = opt.GetValue("AutoSendMode") as string;
            if (!String.IsNullOrEmpty(mode)) config.Mode = ParseMode(mode);
            config.DoubleTapWindowMs = Clamp(ReadInt(opt, "AutoSendDoubleTapMs", DefaultDoubleTapWindowMs),
                MinDoubleTapWindowMs, MaxDoubleTapWindowMs);
            config.TextSettleMs = Clamp(ReadInt(opt, "AutoSendSettleMs", DefaultTextSettleMs),
                MinTextSettleMs, MaxTextSettleMs);
            config.MaxWaitMs = Clamp(ReadInt(opt, "AutoSendMaxWaitMs", DefaultMaxWaitMs),
                MinMaxWaitMs, MaxMaxWaitMs);
            object rawRules = opt.GetValue("AutoSendRules");
            var arr = rawRules as string[];
            if (arr != null) config.Rules = DeserializeRules(arr);
        }
        return config;
    }

    internal void Save()
    {
        DoubleTapWindowMs = Clamp(DoubleTapWindowMs, MinDoubleTapWindowMs, MaxDoubleTapWindowMs);
        TextSettleMs = Clamp(TextSettleMs, MinTextSettleMs, MaxTextSettleMs);
        MaxWaitMs = Clamp(MaxWaitMs, MinMaxWaitMs, MaxMaxWaitMs);
        using (var opt = Registry.CurrentUser.CreateSubKey(UiLanguage.Options))
        {
            opt.SetValue("AutoSendMode", FormatMode(Mode), RegistryValueKind.String);
            opt.SetValue("AutoSendDoubleTapMs", DoubleTapWindowMs, RegistryValueKind.DWord);
            opt.SetValue("AutoSendSettleMs", TextSettleMs, RegistryValueKind.DWord);
            opt.SetValue("AutoSendMaxWaitMs", MaxWaitMs, RegistryValueKind.DWord);
            opt.SetValue("AutoSendRules", SerializeRules(), RegistryValueKind.MultiString);
        }
    }

    static int ReadInt(RegistryKey key, string name, int fallback)
    {
        object v = key.GetValue(name);
        if (v == null) return fallback;
        int parsed;
        if (v is int) return (int)v;
        if (Int32.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out parsed)) return parsed;
        return fallback;
    }
}
