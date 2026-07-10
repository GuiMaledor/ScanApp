using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using ZXing;

namespace ScanApp
{
    static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            // Força o aplicativo a capturar a resolução nativa completa do monitor
            try { SetProcessDPIAware(); } catch { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new HostForm());
        }
    }

    public class HostForm : Form
    {
        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        private const int WM_HOTKEY = 0x0312;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;
        private const uint VK_Q = 0x51;
        private const int HOTKEY_ID = 9000;

        private readonly NotifyIcon trayIcon;

        public HostForm()
        {
            ShowInTaskbar = false;
            WindowState = FormWindowState.Minimized;
            Opacity = 0;
            FormClosing += HostForm_FormClosing;
            Load += HostForm_Load;

            trayIcon = new NotifyIcon();
            trayIcon.Icon = SystemIcons.Asterisk;
            trayIcon.Text = "ScanApp - Pressione Ctrl+Shift+Q";
            trayIcon.Visible = true;

            trayIcon.ContextMenuStrip = new ContextMenuStrip();
            trayIcon.ContextMenuStrip.Items.Add("Sair", null, (s, e) => Application.Exit());
        }

        private void HostForm_Load(object sender, EventArgs e)
        {
            RegisterHotKey(Handle, HOTKEY_ID, MOD_CONTROL | MOD_SHIFT, VK_Q);
        }

        private void HostForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            UnregisterHotKey(Handle, HOTKEY_ID);
            trayIcon.Visible = false;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_ID)
            {
                IntPtr lastWindow = GetForegroundWindow();
                ShowOverlay(lastWindow);
            }
            base.WndProc(ref m);
        }

        private static void ShowOverlay(IntPtr targetWindow)
        {
            using (OverlayForm overlay = new OverlayForm(targetWindow))
            {
                overlay.ShowDialog();
            }
        }

        public static void TypeIntoWindow(IntPtr targetWindow, string text)
        {
            if (targetWindow != IntPtr.Zero)
            {
                SetForegroundWindow(targetWindow);
                Thread.Sleep(150);

                text = text.Replace("{", "{{").Replace("}", "}}").Replace("(", "{(}").Replace(")", "{)}")
                           .Replace("+", "{+}").Replace("^", "{^}").Replace("%", "{%}").Replace("~", "{~}");

                SendKeys.SendWait(text + "{ENTER}");
            }
        }
    }

    public class OverlayForm : Form
    {
        private readonly IntPtr targetWindow;
        private Point startPoint;
        private Point currentPoint;
        private bool isDragging = false;
        private readonly Label statusLabel;

        public OverlayForm(IntPtr target)
        {
            targetWindow = target;
            FormBorderStyle = FormBorderStyle.None;
            TopMost = true;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            BackColor = Color.Black;
            Opacity = 0.3;
            Cursor = Cursors.Cross;

            Rectangle bounds = SystemInformation.VirtualScreen;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(bounds.X, bounds.Y);
            Size = new Size(bounds.Width, bounds.Height);

            statusLabel = new Label();
            statusLabel.Text = "Executando Scanner...";
            statusLabel.Font = new Font("Arial", 20, FontStyle.Bold);
            statusLabel.ForeColor = Color.Yellow;
            statusLabel.BackColor = Color.Transparent;
            statusLabel.AutoSize = true;

            Controls.Add(statusLabel);
            statusLabel.Location = new Point((Screen.PrimaryScreen.Bounds.Width - statusLabel.PreferredWidth) / 2, 40);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                isDragging = true;
                startPoint = e.Location;
                currentPoint = e.Location;
                statusLabel.Visible = false;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (isDragging) currentPoint = e.Location;
            Invalidate();
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (isDragging)
            {
                isDragging = false;
                Opacity = 0;
                Hide();

                Point startScreen = PointToScreen(startPoint);
                Point endScreen = PointToScreen(currentPoint);

                int x = Math.Min(startScreen.X, endScreen.X);
                int y = Math.Min(startScreen.Y, endScreen.Y);
                int width = Math.Abs(endScreen.X - startScreen.X);
                int height = Math.Abs(endScreen.Y - startScreen.Y);

                if (width > 10 && height > 10)
                {
                    ProcessCapture(x, y, width, height);
                }
                Close();
            }
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Point mp = PointToClient(Cursor.Position);

            if (!isDragging)
            {
                using (Pen pen = new Pen(Color.Red, 1))
                {
                    e.Graphics.DrawLine(pen, 0, mp.Y, Width, mp.Y);
                    e.Graphics.DrawLine(pen, mp.X, 0, mp.X, Height);
                }
            }
            else
            {
                using (Pen pen = new Pen(Color.Red, 2))
                {
                    Rectangle rect = new Rectangle(
                        Math.Min(startPoint.X, currentPoint.X),
                        Math.Min(startPoint.Y, currentPoint.Y),
                        Math.Abs(currentPoint.X - startPoint.X),
                        Math.Abs(currentPoint.Y - startPoint.Y)
                    );
                    e.Graphics.DrawRectangle(pen, rect);
                }
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void ProcessCapture(int x, int y, int width, int height)
        {
            string code = "";
            bool success = false;

            try
            {
                using (Bitmap bmpOriginal = new Bitmap(width, height))
                {
                    using (Graphics g = Graphics.FromImage(bmpOriginal))
                    {
                        g.CopyFromScreen(x, y, 0, 0, bmpOriginal.Size, CopyPixelOperation.SourceCopy);
                    }

                    // AUMENTA A IMAGEM EM 2x PARA FACILITAR A LEITURA DE CÓDIGOS FINOS
                    int newWidth = bmpOriginal.Width * 2;
                    int newHeight = bmpOriginal.Height * 2;
                    Bitmap bmpUpscaled = new Bitmap(newWidth, newHeight);
                    using (Graphics gUp = Graphics.FromImage(bmpUpscaled))
                    {
                        gUp.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        gUp.DrawImage(bmpOriginal, 0, 0, newWidth, newHeight);
                    }

                    BarcodeReader reader = new BarcodeReader();
                    reader.Options = new ZXing.Common.DecodingOptions();

                    reader.Options.PossibleFormats = new List<BarcodeFormat>
                    {
                        BarcodeFormat.QR_CODE,
                        BarcodeFormat.CODE_128,
                        BarcodeFormat.CODE_39,
                        BarcodeFormat.EAN_13,
                        BarcodeFormat.EAN_8,
                        BarcodeFormat.ITF,
                        BarcodeFormat.UPC_A,
                        BarcodeFormat.UPC_E,
                        BarcodeFormat.CODABAR
                    };
                    reader.Options.TryHarder = true;

                    Result result = reader.Decode(bmpUpscaled);

                    if (result != null)
                    {
                        code = result.Text;
                        Clipboard.SetText(code);
                        Console.Beep(1000, 200);
                        success = true;
                    }
                    else
                    {
                        Console.Beep(400, 300);
                    }

                    bmpUpscaled.Dispose();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Erro: " + ex.Message);
            }

            if (success)
            {
                ShowToast("✅ Código Lido e Colado!", Color.DarkGreen);
                HostForm.TypeIntoWindow(targetWindow, code);
            }
            else
            {
                ShowToast("❌ Falha na Leitura!", Color.DarkRed);
            }
        }

        private void ShowToast(string message, Color bgColor)
        {
            new Thread(() =>
            {
                using (Form toast = new Form())
                {
                    toast.FormBorderStyle = FormBorderStyle.None;
                    toast.StartPosition = FormStartPosition.CenterScreen;
                    toast.BackColor = bgColor;
                    toast.Size = new Size(350, 80);
                    toast.TopMost = true;

                    Label lbl = new Label();
                    lbl.Text = message;
                    lbl.Font = new Font("Arial", 16, FontStyle.Bold);
                    lbl.ForeColor = Color.White;
                    lbl.Dock = DockStyle.Fill;
                    lbl.TextAlign = ContentAlignment.MiddleCenter;
                    toast.Controls.Add(lbl);

                    System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                    t.Interval = 800;
                    t.Tick += (s, e) => { toast.Close(); };
                    t.Start();

                    Application.Run(toast);
                }
            }).Start();
        }
    }
}