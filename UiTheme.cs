using System;
using Microsoft.Win32;

internal static class UiTheme
{
    const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    internal static string Preference { get; private set; }
    internal static bool IsDark { get; private set; }

    static UiTheme()
    {
        Preference = "auto";
        IsDark = SystemPrefersDark();
    }

    internal static bool SystemPrefersDark()
    {
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey))
            {
                if (key == null) return false;
                object v = key.GetValue("AppsUseLightTheme");
                if (v is int) return ((int)v) == 0;
            }
        }
        catch { }
        return false;
    }

    internal static void Load()
    {
        using (var opt = Registry.CurrentUser.OpenSubKey(UiLanguage.Options))
            Select(opt == null ? null : opt.GetValue("Theme") as string);
    }

    internal static void Select(string preference)
    {
        Preference = preference == "dark" || preference == "light" ? preference : "auto";
        IsDark = Preference == "dark" || (Preference == "auto" && SystemPrefersDark());
    }

    internal static void Save(string preference)
    {
        Select(preference);
        using (var opt = Registry.CurrentUser.CreateSubKey(UiLanguage.Options))
            opt.SetValue("Theme", Preference);
    }

    internal static string ToggleLightDark()
    {
        string next = IsDark ? "light" : "dark";
        Save(next);
        return next;
    }
}
