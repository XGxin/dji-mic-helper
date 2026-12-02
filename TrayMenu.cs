using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed class TrayMenu : ContextMenuStrip
{
    internal readonly ToolStripMenuItem Header=new ToolStripMenuItem();
    internal readonly ToolStripMenuItem Settings=new ToolStripMenuItem();
    internal readonly ToolStripMenuItem AutoSendPage=new ToolStripMenuItem();
    internal readonly ToolStripMenuItem DevicePage=new ToolStripMenuItem();
    internal readonly ToolStripMenuItem AutoSendToggle=new ToolStripMenuItem();
    internal readonly ToolStripMenuItem Startup=new ToolStripMenuItem();
    internal readonly ToolStripMenuItem Logs=new ToolStripMenuItem();
    internal readonly ToolStripMenuItem Quit=new ToolStripMenuItem();
    readonly IndustrialRenderer industrial=new IndustrialRenderer();
    readonly ToolStripSystemRenderer system=new ToolStripSystemRenderer();
    readonly Font menuFont=new Font("Microsoft YaHei UI",9.5f);
    readonly Font headerFont=new Font("Consolas",8.5f,FontStyle.Bold);

    internal TrayMenu()
    {
        Font=menuFont;
        DropShadowEnabled=true;
        Header.Name="header"; Header.Enabled=false; Header.Font=headerFont;
        Settings.Name="settings";
        AutoSendPage.Name="autosendpage";
        DevicePage.Name="devicepage";
        AutoSendToggle.Name="autosend";
        Startup.Name="startup";
        Logs.Name="logs";
        Quit.Name="quit";
        ApplyLanguage();
        Items.AddRange(new ToolStripItem[]{
            Header,
            new ToolStripSeparator(),
            Settings,
            AutoSendPage,
            DevicePage,
            AutoSendToggle,
            new ToolStripSeparator(),
            Startup,
            Logs,
            new ToolStripSeparator(),
            Quit
        });
    }

    internal void ApplyLanguage()
    {
        Settings.Text=UiLanguage.Get("ShortcutSettings");
        AutoSendPage.Text=UiLanguage.Get("AutoSendSettings");
        DevicePage.Text=UiLanguage.Get("DeviceSettings");
        AutoSendToggle.Text=UiLanguage.Get("TrayAutoSend");
        Startup.Text=UiLanguage.Get("Startup");
        Logs.Text=UiLanguage.Get("ViewLog");
        Quit.Text=UiLanguage.Get("Quit");
    }

    internal void SetHeaderStatus(string text)
    {
        Header.Text=String.IsNullOrEmpty(text) ? "DJI MIC MINI 2" : text;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if(disposing) { menuFont.Dispose(); headerFont.Dispose(); }
    }

    protected override void OnOpening(CancelEventArgs e)
    {
        bool contrast=SystemInformation.HighContrast;
        Renderer=contrast ? (ToolStripRenderer)system : industrial;
        ShowImageMargin=contrast;
        ShowCheckMargin=false;
        BackColor=contrast ? SystemColors.Menu : (UiTheme.IsDark ? Color.FromArgb(22,24,29) : Color.FromArgb(250,249,246));
        using(var g=CreateGraphics())
        {
            float scale=g.DpiX/96f;
            Padding=new Padding((int)Math.Round(6*scale));
            int width=(int)Math.Round(218*scale);
            foreach(ToolStripItem item in Items)
            {
                if(item is ToolStripSeparator) continue;
                Font f=item==Header ? headerFont : menuFont;
                int extra=item==Header ? 28 : 76;
                width=Math.Max(width,TextRenderer.MeasureText(g,item.Text,f).Width+(int)Math.Ceiling(extra*scale));
            }
            int rowHeight=Math.Max(Font.Height+(int)Math.Round(13*scale),(int)Math.Round(34*scale));
            int headerHeight=(int)Math.Round(28*scale);
            MinimumSize=new Size(width+Padding.Horizontal,0);
            foreach(ToolStripItem item in Items)
            {
                item.AutoSize=false;
                if(item is ToolStripSeparator)
                    item.Size=new Size(width,(int)Math.Round(9*scale));
                else if(item==Header)
                    item.Size=new Size(width,headerHeight);
                else
                    item.Size=new Size(width,rowHeight);
            }
        }
        base.OnOpening(e);
    }

    sealed class IndustrialRenderer : ToolStripRenderer
    {
        static Color Surface { get { return UiTheme.IsDark ? Color.FromArgb(22,24,29) : Color.FromArgb(250,249,246); } }
        static Color Ink { get { return UiTheme.IsDark ? Color.FromArgb(243,242,238) : Color.FromArgb(20,20,19); } }
        static Color Muted { get { return UiTheme.IsDark ? Color.FromArgb(142,148,160) : Color.FromArgb(116,112,102); } }
        static Color Line { get { return UiTheme.IsDark ? Color.FromArgb(40,44,53) : Color.FromArgb(234,231,223); } }
        static Color Border { get { return UiTheme.IsDark ? Color.FromArgb(52,57,68) : Color.FromArgb(215,211,200); } }
        static Color HoverFill { get { return UiTheme.IsDark ? Color.FromArgb(38,42,52) : Color.FromArgb(20,20,19); } }
        static Color HoverInk { get { return Color.White; } }
        static Color Accent { get { return UiTheme.IsDark ? Color.FromArgb(255,90,31) : Color.FromArgb(255,77,0); } }
        static Color DangerFill { get { return UiTheme.IsDark ? Color.FromArgb(64,24,24) : Color.FromArgb(254,226,226); } }
        static Color DangerInk { get { return UiTheme.IsDark ? Color.FromArgb(248,113,113) : Color.FromArgb(220,38,38); } }

        static GraphicsPath RoundedRect(RectangleF r,float radius)
        {
            float d=radius*2f;
            var path=new GraphicsPath();
            path.AddArc(r.X,r.Y,d,d,180,90);
            path.AddArc(r.Right-d,r.Y,d,d,270,90);
            path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
            path.AddArc(r.X,r.Bottom-d,d,d,90,90);
            path.CloseFigure();
            return path;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(Surface);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using(var pen=new Pen(Border))
                e.Graphics.DrawRectangle(pen,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int inset=(int)Math.Round(10*e.Graphics.DpiX/96f);
            using(var pen=new Pen(Line))
                e.Graphics.DrawLine(pen,inset,e.Item.Height/2,e.Item.Width-inset,e.Item.Height/2);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            float scale=e.Graphics.DpiX/96f;
            bool isHeader=e.Item.Name=="header";
            bool isQuit=e.Item.Name=="quit";
            int left=(int)Math.Round((isHeader ? 24 : 38)*scale);
            int right=(int)Math.Round((isHeader ? 12 : 34)*scale);
            var bounds=new Rectangle(left,0,e.Item.Width-left-right,e.Item.Height);
            Color color=isHeader ? Muted : (isQuit && e.Item.Selected ? DangerInk : (e.Item.Selected ? HoverInk : Ink));
            TextRenderer.DrawText(e.Graphics,e.Text,e.TextFont,bounds,color,
                TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var g=e.Graphics;
            float scale=g.DpiX/96f;
            bool isHeader=e.Item.Name=="header";
            bool isQuit=e.Item.Name=="quit";
            g.SmoothingMode=SmoothingMode.AntiAlias;

            if(isHeader)
            {
                using(var led=new SolidBrush(Accent))
                    g.FillEllipse(led,11*scale,(e.Item.Height-7*scale)/2f,7*scale,7*scale);
                return;
            }

            if(e.Item.Selected)
            {
                var pill=new RectangleF(4*scale,1.5f*scale,e.Item.Width-8*scale,e.Item.Height-3f*scale);
                using(var path=RoundedRect(pill,6f*scale))
                using(var fill=new SolidBrush(isQuit ? DangerFill : HoverFill))
                    g.FillPath(fill,path);
            }

            var state=g.Save();
            try
            {
                g.TranslateTransform(12*scale,(e.Item.Height-16*scale)/2f);
                g.ScaleTransform(scale,scale);
                Color iconColor=isQuit && e.Item.Selected ? DangerInk : (e.Item.Selected ? HoverInk : Ink);
                using(var pen=new Pen(iconColor,1.4f))
                {
                    pen.StartCap=pen.EndCap=LineCap.Round;
                    pen.LineJoin=LineJoin.Round;
                    switch(e.Item.Name)
                    {
                        case "settings":
                            g.DrawRectangle(pen,1.5f,3.5f,13,9);
                            g.DrawLine(pen,4.5f,6.5f,5.2f,6.5f);
                            g.DrawLine(pen,7.7f,6.5f,8.4f,6.5f);
                            g.DrawLine(pen,10.8f,6.5f,11.5f,6.5f);
                            g.DrawLine(pen,5,9.8f,11,9.8f);
                            break;
                        case "autosendpage":
                            g.DrawPolygon(pen,new PointF[]{new PointF(2,8),new PointF(14,2.5f),new PointF(10.5f,13.5f),new PointF(7.8f,9.2f)});
                            g.DrawLine(pen,7.8f,9.2f,14,2.5f);
                            break;
                        case "devicepage":
                            g.DrawLine(pen,2,4.5f,14,4.5f);
                            g.DrawLine(pen,2,8,14,8);
                            g.DrawLine(pen,2,11.5f,14,11.5f);
                            g.DrawEllipse(pen,4.5f,3,3,3);
                            g.DrawEllipse(pen,9,6.5f,3,3);
                            g.DrawEllipse(pen,5.5f,10,3,3);
                            break;
                        case "autosend":
                            g.DrawEllipse(pen,2,2,12,12);
                            g.DrawLines(pen,new PointF[]{new PointF(5.5f,8.2f),new PointF(7.4f,10.2f),new PointF(10.8f,6)});
                            break;
                        case "startup":
                            g.DrawArc(pen,2,2.5f,12,12,-54,288);
                            g.DrawLine(pen,8,1.5f,8,8);
                            break;
                        case "logs":
                            g.DrawLines(pen,new PointF[]{new PointF(3,1.5f),new PointF(10,1.5f),new PointF(13,4.5f),new PointF(13,14.5f),new PointF(3,14.5f),new PointF(3,1.5f)});
                            g.DrawLine(pen,5.5f,7.5f,10.5f,7.5f);
                            g.DrawLine(pen,5.5f,10.5f,10.5f,10.5f);
                            break;
                        case "quit":
                            g.DrawLines(pen,new PointF[]{new PointF(8,2.5f),new PointF(2.5f,2.5f),new PointF(2.5f,13.5f),new PointF(8,13.5f)});
                            g.DrawLine(pen,7,8,14,8);
                            g.DrawLines(pen,new PointF[]{new PointF(11,5),new PointF(14,8),new PointF(11,11)});
                            break;
                    }
                }
            }
            finally { g.Restore(state); }

            var menuItem=e.Item as ToolStripMenuItem;
            if(menuItem!=null && menuItem.Checked)
            {
                using(var dot=new SolidBrush(Accent))
                    g.FillEllipse(dot,e.Item.Width-20*scale,(e.Item.Height-7*scale)/2f,7*scale,7*scale);
            }
        }
    }
}
