using Microsoft.Win32;
using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace visualsensor;

public partial class MainWindow : Window
{
    private const string HwinfoPath = @"SOFTWARE\HWiNFO64\VSB";

    private const string FPS_KEY = "ValueRaw5";
    private const string CPU_KEY = "ValueRaw0";
    private const string GPU_CORE_KEY = "ValueRaw2";
    private const string HOTSPOT_KEY = "ValueRaw3";

    private readonly DispatcherTimer _timer;
    private Forms.NotifyIcon? _trayIcon;
    private bool _allowRealClose;

    // Global hotkey: Ctrl + Alt + F10
    private const int HOTKEY_ID = 9000;
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint VK_F10 = 0x79;

    public MainWindow()
    {
        InitializeComponent();

        Loaded += MainWindow_Loaded;
        Closed += MainWindow_Closed;
        SourceInitialized += MainWindow_SourceInitialized;

        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2)
        };
        _timer.Tick += (_, _) => UpdateOverlay();
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        EnableClickThrough();
        InitializeTrayIcon();
        UpdateOverlay();
        _timer.Start();
    }

    private void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var source = HwndSource.FromHwnd(hwnd);
        source?.AddHook(WndProc);

        if (!RegisterHotKey(hwnd, HOTKEY_ID, MOD_CONTROL | MOD_ALT, VK_F10))
        {
            Forms.MessageBox.Show("Could not register Ctrl+Alt+F10 hotkey.", "Overlay");
        }
    }

    private void InitializeTrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();

        var showItem = new Forms.ToolStripMenuItem("Show Overlay");
        showItem.Click += (_, _) => ShowOverlay();

        var hideItem = new Forms.ToolStripMenuItem("Hide Overlay");
        hideItem.Click += (_, _) => HideOverlay();

        var closeItem = new Forms.ToolStripMenuItem("Close");
        closeItem.Click += (_, _) => ExitApplication();

        menu.Items.Add(showItem);
        menu.Items.Add(hideItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(closeItem);

        _trayIcon = new Forms.NotifyIcon
        {
            Text = "Visual Sensor",
            Visible = true,
            ContextMenuStrip = menu
        };

        try
        {
            _trayIcon.Icon = new Drawing.Icon("app.ico");
        }
        catch
        {
            _trayIcon.Icon = Drawing.SystemIcons.Application;
        }

        _trayIcon.DoubleClick += (_, _) =>
        {
            if (IsOverlayVisible())
                HideOverlay();
            else
                ShowOverlay();
        };
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowRealClose)
        {
            e.Cancel = true;
            HideOverlay();
            return;
        }

        base.OnClosing(e);
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        UnregisterHotKey(hwnd, HOTKEY_ID);

        _trayIcon?.Dispose();
        _trayIcon = null;
    }

    private void ExitApplication()
    {
        _allowRealClose = true;
        _trayIcon?.Dispose();
        _trayIcon = null;
        System.Windows.Application.Current.Shutdown();
    }

    private void ShowOverlay()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private void HideOverlay()
    {
        Hide();
    }

    private bool IsOverlayVisible()
    {
        return IsVisible;
    }

    private void ToggleOverlay()
    {
        if (IsOverlayVisible())
            HideOverlay();
        else
            ShowOverlay();
    }

    private void UpdateOverlay()
    {
        float? fps = ReadSensor(FPS_KEY);
        float? cpu = ReadSensor(CPU_KEY);
        float? gpu = ReadSensor(GPU_CORE_KEY);
        float? hotspot = ReadSensor(HOTSPOT_KEY);

        OverlayText.Text =
            $"FPS  {Format(fps)}\n" +
            $"CPU  {Format(cpu)} °C\n" +
            $"GPU  {Format(gpu)} °C\n" +
            $"HOT  {Format(hotspot)} °C";
    }

    private static float? ReadSensor(string keyName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(HwinfoPath);
        var value = key?.GetValue(keyName)?.ToString();

        if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
            return result;

        if (float.TryParse(value, out result))
            return result;

        return null;
    }

    private static string Format(float? value) =>
        value.HasValue ? value.Value.ToString("F0", CultureInfo.InvariantCulture) : "N/A";

    private void EnableClickThrough()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
        exStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW;
        SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID)
        {
            ToggleOverlay();
            handled = true;
        }

        return IntPtr.Zero;
    }

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WM_HOTKEY = 0x0312;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}