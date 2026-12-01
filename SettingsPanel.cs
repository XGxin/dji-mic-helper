using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;

[assembly: AssemblyTitle("DJI 麦克风助手")]
[assembly: AssemblyProduct("DJI 麦克风助手")]
[assembly: AssemblyDescription("DJI Mic 发射器电量和语音快捷键")]

internal sealed class SettingsPanel : Window
{
    readonly Grid root;
    readonly WrapPanel caps;
    readonly TextBlock values, connection, counter, feedback, battery;
    readonly Ellipse dot;
    readonly ListBox navigation;
    readonly FrameworkElement shortcutPage, generalPage;
    readonly Dictionary<string,object> palette = new Dictionary<string,object>();
    internal readonly Button RecordButton, LogButton;
    internal readonly CheckBox StartupBox;
    internal event Action LeavingShortcutPage;
    bool exiting;

    internal SettingsPanel()
    {
        Title="DJI 麦克风助手 · 设置";
        Width=580; MinHeight=316;
        SizeToContent=SizeToContent.Height;
        ResizeMode=ResizeMode.CanMinimize;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        WindowChrome.SetWindowChrome(this,new WindowChrome {
            CaptionHeight=28, GlassFrameThickness=new Thickness(0), ResizeBorderThickness=new Thickness(0),
            CornerRadius=new CornerRadius(0), UseAeroCaptionButtons=false
        });
        var assembly=typeof(SettingsPanel).Assembly;
        using(var stream=assembly.GetManifestResourceStream("SettingsPanel.xaml"))
            root=(Grid)XamlReader.Load(stream);
        Content=root;
        caps=(WrapPanel)root.FindName("KeyCaps");
        values=(TextBlock)root.FindName("KeyValues");
        connection=(TextBlock)root.FindName("Connection");
        battery=(TextBlock)root.FindName("Battery");
        counter=(TextBlock)root.FindName("Counter");
        feedback=(TextBlock)root.FindName("Feedback");
        dot=(Ellipse)root.FindName("StateDot");
        RecordButton=(Button)root.FindName("RecordButton");
        LogButton=(Button)root.FindName("LogButton");
        StartupBox=(CheckBox)root.FindName("StartupBox");
        navigation=(ListBox)root.FindName("Navigation");
        shortcutPage=(FrameworkElement)root.FindName("ShortcutPage");
        generalPage=(FrameworkElement)root.FindName("GeneralPage");
        navigation.SelectionChanged+=delegate {
            bool shortcuts=navigation.SelectedIndex==0;
            if(!shortcuts && LeavingShortcutPage!=null) LeavingShortcutPage();
            shortcutPage.Visibility=shortcuts ? Visibility.Visible : Visibility.Collapsed;
            generalPage.Visibility=shortcuts ? Visibility.Collapsed : Visibility.Visible;
        };
        ((Button)root.FindName("CloseButton")).Click+=delegate { Close(); };
        ((Button)root.FindName("MinimizeButton")).Click+=delegate { WindowState=WindowState.Minimized; };
        using(var stream=assembly.GetManifestResourceStream("MicHelper.png"))
            Icon=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
        ((Image)root.FindName("BrandImage")).Source=Icon;
        foreach(object key in root.Resources.Keys)
            if(key is string && root.Resources[key] is Brush) palette.Add((string)key,root.Resources[key]);
        ApplyColors();
        SystemParameters.StaticPropertyChanged+=SystemChanged;
        ElementHost.EnableModelessKeyboardInterop(this);
    }

    void SystemChanged(object sender,PropertyChangedEventArgs e)
    {
        if(e.PropertyName=="HighContrast")
            Dispatcher.BeginInvoke(new Action(delegate { if(!exiting) ApplyColors(); }));
    }
    void ApplyColors()
    {
        foreach(var entry in palette)
        {
            object brush=entry.Value;
            if(SystemParameters.HighContrast)
            {
                switch(entry.Key)
                {
                    case "Paper": case "Rail": brush=SystemColors.WindowBrush; break;
                    case "OnGreen": case "SelectedInk": brush=SystemColors.HighlightTextBrush; break;
                    case "Green": case "GreenHover": case "GreenDown": case "Selected": brush=SystemColors.HighlightBrush; break;
                    case "Hover": brush=SystemColors.ControlBrush; break;
                    default: brush=SystemColors.WindowTextBrush; break;
                }
            }
            root.Resources[entry.Key]=brush;
        }
        Background=(Brush)root.Resources["Paper"];
    }
    internal IntPtr WindowHandle { get { return new WindowInteropHelper(this).Handle; } }
    internal void Open()
    {
        if(!IsVisible) Show();
        if(WindowState==WindowState.Minimized) WindowState=WindowState.Normal;
        Activate();
    }
    internal void OpenShortcuts()
    {
        navigation.SelectedIndex=0;
        Open();
    }
    protected override void OnClosing(CancelEventArgs e)
    {
        if(!exiting) { e.Cancel=true; Hide(); }
        base.OnClosing(e);
    }
    internal void Shutdown()
    {
        exiting=true;
        SystemParameters.StaticPropertyChanged-=SystemChanged;
        Close();
    }
    internal void SetFeedback(string text)
    {
        feedback.Text=text;
        feedback.Visibility=String.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }
    internal void SetStatus(string state,bool online,int taps)
    {
        connection.Text=state;
        dot.SetResourceReference(Shape.FillProperty,online ? "Online" : "Offline");
        counter.Text="本次已发送 "+taps+" 次";
    }
    internal void SetBattery(string text)
    {
        battery.Text=text;
        battery.Visibility=String.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }
    static string KeyLabel(string key)
    {
        switch(key) {
            case "LCtrl": return "左 Ctrl"; case "RCtrl": return "右 Ctrl";
            case "LShift": return "左 Shift"; case "RShift": return "右 Shift";
            case "LAlt": return "左 Alt"; case "RAlt": return "右 Alt";
            case "LWin": return "左 Win"; case "RWin": return "右 Win";
            default: return key;
        }
    }
    internal void SetKeys(string name,string keyValues)
    {
        caps.Children.Clear();
        foreach(string key in name.Split(new string[]{" + "},StringSplitOptions.None))
        {
            if(caps.Children.Count!=0)
            {
                var plus=new TextBlock {Text="+",Margin=new Thickness(1,0,6,0),VerticalAlignment=VerticalAlignment.Center};
                plus.SetResourceReference(TextBlock.ForegroundProperty,"Muted");
                caps.Children.Add(plus);
            }
            var label=new TextBlock {Text=KeyLabel(key),FontSize=14,TextWrapping=TextWrapping.Wrap};
            var cap=new Border {Child=label,CornerRadius=new CornerRadius(4),BorderThickness=new Thickness(1),
                                Margin=new Thickness(0,2,4,2),Padding=new Thickness(9,4,9,4)};
            cap.SetResourceReference(Border.BackgroundProperty,"Rail");
            cap.SetResourceReference(Border.BorderBrushProperty,"Line");
            caps.Children.Add(cap);
        }
        values.Text=String.IsNullOrEmpty(keyValues) ? "" : "键值   "+keyValues;
        values.Visibility=values.Text.Length==0 ? Visibility.Collapsed : Visibility.Visible;
    }
}
