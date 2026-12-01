using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Xml;
using Microsoft.Win32;

internal static class UiLanguage
{
    internal const string Options = @"Software\DjiMicVoiceToggle";
    static readonly Dictionary<string,string[]> messages = LoadMessages();
    static readonly CultureInfo windowsLanguage = CultureInfo.CurrentUICulture;
    internal static string Preference { get; private set; }
    internal static bool English { get; private set; }
    internal static IEnumerable<string> Keys { get { return messages.Keys; } }

    static Dictionary<string,string[]> LoadMessages()
    {
        var result = new Dictionary<string,string[]>();
        var document = new XmlDocument();
        using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("Strings.xml"))
            document.Load(input);
        foreach (XmlElement row in document.DocumentElement.ChildNodes)
            result.Add(row.Name, new string[]{row.GetAttribute("zh"), row.GetAttribute("en")});
        return result;
    }

    internal static void Load()
    {
        using (var options = Registry.CurrentUser.OpenSubKey(Options))
            Select(options == null ? null : options.GetValue("Language") as string);
    }

    internal static void Select(string preference)
    {
        Preference = preference == "en" || preference == "zh-CN" ? preference : "auto";
        English = Preference == "en" || (Preference == "auto" && windowsLanguage.TwoLetterISOLanguageName != "zh");
    }

    internal static void Save(string preference)
    {
        using (var options = Registry.CurrentUser.CreateSubKey(Options))
            options.SetValue("Language", preference);
        Select(preference);
    }

    internal static string Get(string key) { return messages[key][English ? 1 : 0]; }
    internal static string Format(string key, params object[] args)
    {
        return String.Format(English ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("zh-CN"), Get(key), args);
    }
}
