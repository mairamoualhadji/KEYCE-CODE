using System.Runtime.InteropServices;
using KeyceCode.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace KeyceCode.Views;

/// <summary>
/// Fenêtre principale moderne sans bordure système hébergeant le workbench WebView2 (Monaco + Codicons).
/// Conserve le redimensionnement natif Win32, le Snap Windows et l'icône officielle KEYCE CODE.
/// </summary>
public sealed class WebWorkbenchForm : Form
{
    private const int WmNcHitTest = 0x0084;
    private const int WmNcCalcSize = 0x0083;
    private const int HtLeft = 10;
    private const int HtRight = 11;
    private const int HtTop = 12;
    private const int HtTopLeft = 13;
    private const int HtTopRight = 14;
    private const int HtBottom = 15;
    private const int HtBottomLeft = 16;
    private const int HtBottomRight = 17;
    private const int ResizeBorder = 6;

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    private readonly WebView2 webView = new() { Dock = DockStyle.Fill };
    private WorkbenchBridge? bridge;

    public WebWorkbenchForm()
    {
        Text = "KEYCE CODE";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1440, 900);
        MinimumSize = new Size(920, 600);
        FormBorderStyle = FormBorderStyle.None;
        BackColor = Color.FromArgb(24, 24, 24);
        DoubleBuffered = true;

        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Brand", "keyce-code.ico");
        if (File.Exists(iconPath))
        {
            Icon = new Icon(iconPath);
        }

        Controls.Add(webView);
        Load += async (_, _) => await InitializeWebViewAsync();
        FormClosed += (_, _) => bridge?.Dispose();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.Style |= 0x00040000; // WS_THICKFRAME (Aero Snap + redimensionnement)
            cp.Style |= 0x00020000; // WS_MINIMIZEBOX
            cp.Style |= 0x00010000; // WS_MAXIMIZEBOX
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmNcCalcSize && m.WParam != IntPtr.Zero)
        {
            m.Result = IntPtr.Zero;
            return;
        }

        if (m.Msg == WmNcHitTest && WindowState == FormWindowState.Normal)
        {
            var pt = PointToClient(new Point(m.LParam.ToInt32() & 0xFFFF, m.LParam.ToInt32() >> 16));
            var hit = GetResizeHitTest(pt);
            if (hit != 0)
            {
                m.Result = (IntPtr)hit;
                return;
            }
        }

        base.WndProc(ref m);
    }

    private int GetResizeHitTest(Point pt)
    {
        var left = pt.X <= ResizeBorder;
        var right = pt.X >= ClientSize.Width - ResizeBorder;
        var top = pt.Y <= ResizeBorder;
        var bottom = pt.Y >= ClientSize.Height - ResizeBorder;

        if (top && left) return HtTopLeft;
        if (top && right) return HtTopRight;
        if (bottom && left) return HtBottomLeft;
        if (bottom && right) return HtBottomRight;
        if (left) return HtLeft;
        if (right) return HtRight;
        if (top) return HtTop;
        if (bottom) return HtBottom;
        return 0;
    }

    private async Task InitializeWebViewAsync()
    {
        var userDataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KeyceCode",
            "WebView2");

        var env = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
        await webView.EnsureCoreWebView2Async(env);

        var core = webView.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;

        var webRoot = Path.Combine(AppContext.BaseDirectory, "Assets", "Web");
        core.SetVirtualHostNameToFolderMapping("keyce.app", webRoot, CoreWebView2HostResourceAccessKind.Allow);

        bridge = new WorkbenchBridge(
            json =>
            {
                if (IsDisposed) return;
                BeginInvoke(() =>
                {
                    if (!IsDisposed && webView.CoreWebView2 is not null)
                        webView.CoreWebView2.PostWebMessageAsJson(json);
                });
            },
            HandleWindowAction);

        core.WebMessageReceived += async (_, e) =>
        {
            if (bridge is not null)
            {
                // app.js posts a JSON string.  Reading that string directly
                // avoids WebMessageAsJson adding one extra JSON-string layer.
                var message = e.TryGetWebMessageAsString();
                await bridge.HandleRawMessageAsync(message);
            }
        };

        core.Navigate("https://keyce.app/index.html");
    }

    private object? HandleWindowAction(string action)
    {
        if (InvokeRequired)
            return Invoke(() => HandleWindowAction(action));

        if (action == "window/minimize")
        {
            WindowState = FormWindowState.Minimized;
            return true;
        }

        if (action == "window/maximize")
        {
            if (WindowState == FormWindowState.Maximized)
            {
                WindowState = FormWindowState.Normal;
            }
            else
            {
                MaximizedBounds = Screen.FromHandle(Handle).WorkingArea;
                WindowState = FormWindowState.Maximized;
            }
            return WindowState == FormWindowState.Maximized;
        }

        if (action == "window/close")
        {
            Close();
            return true;
        }

        if (action == "window/drag")
        {
            ReleaseCapture();
            SendMessage(Handle, 0x00A1, (IntPtr)2, IntPtr.Zero); // WM_NCLBUTTONDOWN HTCAPTION
            return true;
        }

        if (action == "dialog/pickFolder")
        {
            using var dlg = new FolderBrowserDialog
            {
                Description = "Ouvrir un dossier dans KEYCE CODE",
                UseDescriptionForTitle = true
            };
            return dlg.ShowDialog(this) == DialogResult.OK ? dlg.SelectedPath : null;
        }

        if (action == "dialog/pickFile")
        {
            using var dlg = new OpenFileDialog
            {
                Title = "Ouvrir un fichier",
                Filter = "Tous les fichiers (*.*)|*.*"
            };
            return dlg.ShowDialog(this) == DialogResult.OK ? dlg.FileName : null;
        }

        if (action.StartsWith("dialog/saveFile|", StringComparison.Ordinal))
        {
            var suggested = action["dialog/saveFile|".Length..];
            using var dlg = new SaveFileDialog
            {
                Title = "Enregistrer sous",
                FileName = suggested,
                Filter = "Tous les fichiers (*.*)|*.*"
            };
            return dlg.ShowDialog(this) == DialogResult.OK ? dlg.FileName : null;
        }

        return null;
    }
}
