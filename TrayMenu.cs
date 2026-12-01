using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed class TrayMenu : ContextMenuStrip
{
    internal readonly ToolStripMenuItem Settings=new ToolStripMenuItem();
    internal readonly ToolStripMenuItem Startup=new ToolStripMenuItem();
    internal readonly ToolStripMenuItem Logs=new ToolStripMenuItem();
    internal readonly ToolStripMenuItem Quit=new ToolStripMenuItem();
    readonly TrayRenderer flat=new TrayRenderer();
    readonly ToolStripSystemRenderer system=new ToolStripSystemRenderer();
    readonly Font menuFont=new Font("Microsoft YaHei UI",10f);

    internal TrayMenu()
    {
        Font=menuFont;
        ApplyLanguage();
        Settings.Name="settings"; Startup.Name="startup"; Logs.Name="logs"; Quit.Name="quit";
        Items.AddRange(new ToolStripItem[]{ Settings,Startup,Logs,new ToolStripSeparator(),Quit });
    }
    internal void ApplyLanguage()
    {
        Settings.Text=UiLanguage.Get("ShortcutSettings");
        Startup.Text=UiLanguage.Get("Startup");
        Logs.Text=UiLanguage.Get("ViewLog");
        Quit.Text=UiLanguage.Get("Quit");
    }
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if(disposing) menuFont.Dispose();
    }
    protected override void OnOpening(CancelEventArgs e)
    {
        bool contrast=SystemInformation.HighContrast;
        Renderer=contrast ? (ToolStripRenderer)system : flat;
        ShowImageMargin=contrast;
        ShowCheckMargin=false;
        BackColor=contrast ? SystemColors.Menu : Color.White;
        using(var g=CreateGraphics())
        {
            float scale=g.DpiX/96f;
            Padding=new Padding((int)Math.Round(5*scale));
            int width=(int)Math.Round(188*scale);
            foreach(ToolStripItem item in Items)
                width=Math.Max(width,TextRenderer.MeasureText(g,item.Text,Font).Width+(int)Math.Ceiling(64*scale));
            int rowHeight=Math.Max(Font.Height+(int)Math.Round(12*scale),(int)Math.Round(33*scale));
            MinimumSize=new Size(width+Padding.Horizontal,0);
            foreach(ToolStripItem item in Items)
            {
                item.AutoSize=false;
                item.Size=new Size(width,item is ToolStripSeparator ? (int)Math.Round(9*scale) : rowHeight);
            }
        }
        base.OnOpening(e);
    }

    sealed class TrayRenderer : ToolStripRenderer
    {
        static readonly Color ink=Color.FromArgb(42,45,43);
        static readonly Color line=Color.FromArgb(222,225,223);
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(Color.White);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using(var pen=new Pen(line))
                e.Graphics.DrawRectangle(pen,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int inset=(int)Math.Round(8*e.Graphics.DpiX/96);
            using(var pen=new Pen(line))
                e.Graphics.DrawLine(pen,inset,e.Item.Height/2,e.Item.Width-inset,e.Item.Height/2);
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            float scale=e.Graphics.DpiX/96f;
            int left=(int)Math.Round(37*scale);
            var bounds=new Rectangle(left,0,e.Item.Width-left-(int)Math.Round(24*scale),e.Item.Height);
            TextRenderer.DrawText(e.Graphics,e.Text,e.TextFont,bounds,ink,
                TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var g=e.Graphics;
            if(e.Item.Selected)
                using(var hover=new SolidBrush(Color.FromArgb(237,240,238)))
                    g.FillRectangle(hover,4,1,e.Item.Width-4,e.Item.Height-2);
            var state=g.Save();
            try
            {
                float scale=g.DpiX/96f;
                g.TranslateTransform(10*scale,(e.Item.Height-16*scale)/2);
                g.ScaleTransform(scale,scale);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                using(var pen=new Pen(ink,1.35f))
                {
                    pen.StartCap=pen.EndCap=LineCap.Round;
                    pen.LineJoin=LineJoin.Round;
                    switch(e.Item.Name)
                    {
                        case "settings":
                            g.DrawRectangle(pen,1,3,14,10);
                            for(int x=4;x<=12;x+=4)g.DrawLine(pen,x,6,x+0.65f,6);
                            g.DrawLine(pen,5,10,11,10);
                            break;
                        case "startup":
                            g.DrawArc(pen,2,2,12,12,-54,288);
                            g.DrawLine(pen,8,1,8,8);
                            break;
                        case "logs":
                            g.DrawLines(pen,new Point[]{new Point(3,1),new Point(10,1),new Point(13,4),new Point(13,15),new Point(3,15),new Point(3,1)});
                            g.DrawLine(pen,6,7,10,7);g.DrawLine(pen,6,10,10,10);
                            break;
                        case "quit":
                            g.DrawLines(pen,new Point[]{new Point(8,2),new Point(2,2),new Point(2,14),new Point(8,14)});
                            g.DrawLine(pen,7,8,15,8);
                            g.DrawLines(pen,new Point[]{new Point(11,4),new Point(15,8),new Point(11,12)});
                            break;
                    }
                    var item=e.Item as ToolStripMenuItem;
                    if(item!=null && item.Checked)
                    {
                        g.TranslateTransform(e.Item.Width/scale-37,0);
                        pen.Color=Color.FromArgb(7,137,69);pen.Width=2;
                        g.DrawLines(pen,new Point[]{new Point(2,8),new Point(5,11),new Point(12,4)});
                    }
                }
            }
            finally { g.Restore(state); }
        }
    }
}
