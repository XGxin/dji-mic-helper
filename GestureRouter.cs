using System;

internal enum GestureActionKind
{
    None = 0,
    TriggerDictation = 1,
    TriggerDictationAndAutoSend = 2
}

internal struct GestureDecision
{
    internal GestureActionKind Kind;
    internal IntPtr TargetHwnd;
    internal string DictationStartText;
}

internal sealed class GestureRouter
{
    internal const int DictationSessionTimeoutMs = 120000;

    bool dictating;
    IntPtr dictationHwnd;
    int dictationStartTick;
    string dictationStartText;

    internal bool IsDictating { get { return dictating; } }

    internal void UpdateDictationStartText(IntPtr hwnd, string text)
    {
        if (dictating && hwnd != IntPtr.Zero && dictationHwnd == hwnd)
            dictationStartText = text;
    }

    internal void Reset()
    {
        dictating = false;
        dictationHwnd = IntPtr.Zero;
        dictationStartTick = 0;
        dictationStartText = null;
    }

    static int Elapsed(int nowTick, int thenTick)
    {
        return unchecked(nowTick - thenTick);
    }

    internal GestureDecision OnClick(AutoSendMode mode, int nowTick,
                                     IntPtr foregroundHwnd, bool whitelisted, string textSnapshot)
    {
        if (mode == AutoSendMode.Off)
        {
            Reset();
            return new GestureDecision { Kind = GestureActionKind.TriggerDictation, TargetHwnd = foregroundHwnd };
        }

        if (!dictating)
        {
            dictating = true;
            dictationHwnd = foregroundHwnd;
            dictationStartTick = nowTick;
            dictationStartText = textSnapshot;
            return new GestureDecision { Kind = GestureActionKind.TriggerDictation, TargetHwnd = foregroundHwnd };
        }

        int duration = Elapsed(nowTick, dictationStartTick);
        bool sameWindow = foregroundHwnd != IntPtr.Zero && foregroundHwnd == dictationHwnd;
        if (!sameWindow || duration < 0 || duration > DictationSessionTimeoutMs)
        {
            // Stale dictation or window switched: start tracking a new dictation session instead of risking a false send.
            dictationHwnd = foregroundHwnd;
            dictationStartTick = nowTick;
            dictationStartText = textSnapshot;
            return new GestureDecision { Kind = GestureActionKind.TriggerDictation, TargetHwnd = foregroundHwnd };
        }

        string startText = dictationStartText;
        dictating = false;
        dictationHwnd = IntPtr.Zero;
        dictationStartText = null;

        if (whitelisted)
        {
            return new GestureDecision {
                Kind = GestureActionKind.TriggerDictationAndAutoSend,
                TargetHwnd = foregroundHwnd,
                DictationStartText = startText
            };
        }
        return new GestureDecision { Kind = GestureActionKind.TriggerDictation, TargetHwnd = foregroundHwnd };
    }
}
