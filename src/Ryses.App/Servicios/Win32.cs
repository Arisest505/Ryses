using System.Runtime.InteropServices;

namespace Ryses.App;

/// <summary>Llamadas nativas usadas por la ventana de transmisión y el mapeador.</summary>
public static class Win32
{
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; public int Ancho => Right - Left; public int Alto => Bottom - Top; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr dwExtraInfo; }

    public delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    public const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
    public const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
    public const int WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_RBUTTONDOWN = 0x204, WM_RBUTTONUP = 0x205,
                     WM_MBUTTONDOWN = 0x207, WM_MBUTTONUP = 0x208, WM_XBUTTONDOWN = 0x20B, WM_XBUTTONUP = 0x20C, WM_MOUSEWHEEL = 0x20A;
    public const int WM_INPUT = 0xFF;
    public const uint LLKHF_INJECTED = 0x10, LLMHF_INJECTED = 0x01;

    public const int GWL_EXSTYLE = -20;
    public const long WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;
    public static readonly IntPtr HWND_TOPMOST = new(-1), HWND_NOTOPMOST = new(-2);
    public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;

    [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int idHook, HookProc fn, IntPtr hMod, uint threadId);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string? name);

    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hWnd, out RECT r);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hWnd, ref POINT p);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern bool ClipCursor(ref RECT r);
    [DllImport("user32.dll", EntryPoint = "ClipCursor")] public static extern bool LiberarCursor(IntPtr nada);
    [DllImport("user32.dll")] private static extern int ShowCursor(bool bShow);

    private static int _nivelCursor;
    private static bool _cursorSistemaOculto;

    [DllImport("user32.dll")] private static extern IntPtr CreateCursor(IntPtr hInst, int x, int y, int w, int h, byte[] and, byte[] xor);
    [DllImport("user32.dll")] private static extern bool SetSystemCursor(IntPtr hcur, uint id);
    [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint action, uint param, IntPtr pv, uint winIni);
    private static readonly uint[] CursoresSistema = { 32512, 32513, 32514, 32515, 32516, 32642, 32643, 32644, 32645, 32646, 32648, 32649, 32650, 32651 };

    /// <summary>
    /// Oculta el cursor mientras el mapeador está activo. ShowCursor solo vale sobre ventanas propias
    /// (y la del iPhone es de otro proceso), así que además se cambian los cursores del sistema por uno
    /// transparente; MostrarCursor los restaura. Se llama seguido: solo actúa la primera vez.
    /// </summary>
    public static void OcultarCursor()
    {
        while (_nivelCursor >= 0) _nivelCursor = ShowCursor(false);
        if (_cursorSistemaOculto) return;
        _cursorSistemaOculto = true;
        var and = Enumerable.Repeat((byte)0xFF, 32 * 32 / 8).ToArray();
        var xor = new byte[32 * 32 / 8];
        foreach (var id in CursoresSistema)
        {
            var vacio = CreateCursor(IntPtr.Zero, 0, 0, 32, 32, and, xor);
            if (vacio != IntPtr.Zero) SetSystemCursor(vacio, id);   // SetSystemCursor se queda con el handle
        }
    }

    public static void MostrarCursor()
    {
        while (_nivelCursor < 0) _nivelCursor = ShowCursor(true);
        if (!_cursorSistemaOculto) return;
        _cursorSistemaOculto = false;
        RestaurarCursoresSistema();
    }

    /// <summary>Vuelve a cargar los cursores del usuario (también al abrir Ryses, por si se cerró a la fuerza con el cursor oculto).</summary>
    public static void RestaurarCursoresSistema()
    {
        try { SystemParametersInfo(0x57 /* SPI_SETCURSORS */, 0, IntPtr.Zero, 0); } catch { }
    }
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr hMon, ref MONITORINFO mi);

    public static RECT Monitor(IntPtr hwnd, bool trabajo = true)
    {
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref mi);
        return trabajo ? mi.rcWork : mi.rcMonitor;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr LoadImage(IntPtr hInst, string name, uint type, int cx, int cy, uint load);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")] public static extern IntPtr SendMessageTexto(IntPtr hWnd, uint msg, IntPtr w, string l);

    /// <summary>Pone el icono y el título de Ryses en una ventana (también de otro proceso).</summary>
    [DllImport("user32.dll", EntryPoint = "SetClassLongPtrW")] private static extern IntPtr SetClassLongPtr(IntPtr hWnd, int index, IntPtr value);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Marca de Ryses en una ventana ajena (la del iPhone): icono, título y barra negra con detalles dorados.</summary>
    public static void Identidad(IntPtr hwnd, string? rutaIco, string titulo)
    {
        if (hwnd == IntPtr.Zero) return;
        if (rutaIco != null && System.IO.File.Exists(rutaIco))
        {
            var chico = LoadImage(IntPtr.Zero, rutaIco, 1, 16, 16, 0x10);
            var grande = LoadImage(IntPtr.Zero, rutaIco, 1, 32, 32, 0x10);
            var enorme = LoadImage(IntPtr.Zero, rutaIco, 1, 256, 256, 0x10);
            if (chico != IntPtr.Zero) { SendMessage(hwnd, 0x80, IntPtr.Zero, chico); SetClassLongPtr(hwnd, -34, chico); }
            if (grande != IntPtr.Zero) SendMessage(hwnd, 0x80, new IntPtr(1), enorme != IntPtr.Zero ? enorme : grande);
            if (enorme != IntPtr.Zero) SetClassLongPtr(hwnd, -14, enorme);
        }
        SendMessageTexto(hwnd, 0x0C, IntPtr.Zero, titulo);
        try
        {
            int oscuro = 1; DwmSetWindowAttribute(hwnd, 20, ref oscuro, 4);              // modo oscuro
            int barra = Tema.Bgr(Tema.Oscuro); DwmSetWindowAttribute(hwnd, 35, ref barra, 4);   // barra con el negro del tema
            int texto = Tema.Bgr(Tema.AcentoClaro); DwmSetWindowAttribute(hwnd, 36, ref texto, 4);   // título con el color del tema
            int borde = Tema.Bgr(Tema.Acento); DwmSetWindowAttribute(hwnd, 34, ref borde, 4);   // borde con el color del tema
            int esquinas = 1; DwmSetWindowAttribute(hwnd, 33, ref esquinas, 4);   // rectas: la barra lateral se une sin hueco
        }
        catch { }
    }

    public delegate bool EnumProc(IntPtr hWnd, IntPtr l);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc fn, IntPtr l);

    /// <summary>Rectángulo del área cliente en coordenadas de pantalla (píxeles físicos).</summary>
    public static RECT? AreaCliente(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || IsIconic(hwnd)) return null;
        if (!GetClientRect(hwnd, out var r)) return null;
        var p = new POINT();
        if (!ClientToScreen(hwnd, ref p)) return null;
        return new RECT { Left = p.X, Top = p.Y, Right = p.X + r.Ancho, Bottom = p.Y + r.Alto };
    }

    /// <summary>Primera ventana visible con título del proceso indicado.</summary>
    public static IntPtr VentanaDeProceso(int pid)
    {
        var hallada = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out var p);
            if (p == pid && IsWindowVisible(h)) { hallada = h; return false; }
            return true;
        }, IntPtr.Zero);
        return hallada;
    }

    public static void EstiloExtendido(IntPtr hwnd, long agregar, long quitar)
    {
        var actual = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr((actual | agregar) & ~quitar));
    }

    // ------------------------------------------------------------------ Raw Input (movimiento real del mouse)

    [StructLayout(LayoutKind.Sequential)]
    public struct RAWINPUTDEVICE { public ushort usUsagePage, usUsage; public uint dwFlags; public IntPtr hwndTarget; }
    public const uint RIDEV_INPUTSINK = 0x100, RIDEV_REMOVE = 0x1, RID_INPUT = 0x10000003, RIM_TYPEMOUSE = 0;
    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devs, uint num, uint size);
    [DllImport("user32.dll")] public static extern unsafe uint GetRawInputData(IntPtr hRaw, uint cmd, void* data, ref uint size, uint headerSize);

    /// <summary>Lee el desplazamiento relativo de un WM_INPUT de mouse (conteos del sensor, sin aceleración de Windows).</summary>
    public static unsafe bool LeerMovimientoRaw(IntPtr lParam, out int dx, out int dy)
    {
        dx = dy = 0;
        var cabecera = (uint)(8 + 2 * IntPtr.Size);
        byte* buf = stackalloc byte[96];
        uint tam = 96;
        if (GetRawInputData(lParam, RID_INPUT, buf, ref tam, cabecera) == unchecked((uint)-1)) return false;
        if (*(uint*)buf != RIM_TYPEMOUSE) return false;
        var m = buf + cabecera;
        var flags = *(ushort*)m;
        if ((flags & 1) != 0) return false;          // MOUSE_MOVE_ABSOLUTE (tabletas, escritorio remoto): no sirve
        dx = *(int*)(m + 12);
        dy = *(int*)(m + 16);
        return true;
    }

    // ------------------------------------------------------------------ Temporizador de alta precisión (ritmo de la cámara)

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWaitableTimerExW(IntPtr attrs, string? name, uint flags, uint access);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetWaitableTimer(IntPtr h, ref long due, int period, IntPtr fn, IntPtr arg, bool resume);
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint ms);

    /// <summary>Temporizador de Windows de alta resolución (Windows 10 1803+). Si no existe, se usa timeBeginPeriod(1).</summary>
    public static IntPtr CrearTemporizadorPreciso()
    {
        var h = CreateWaitableTimerExW(IntPtr.Zero, null, 0x2 /* HIGH_RESOLUTION */, 0x1F0003);
        if (h == IntPtr.Zero) timeBeginPeriod(1);
        return h;
    }

    public static void Esperar(IntPtr temporizador, int ms)
    {
        if (temporizador == IntPtr.Zero) { Thread.Sleep(ms); return; }
        long due = -10000L * ms;   // relativo, en unidades de 100 ns
        if (SetWaitableTimer(temporizador, ref due, 0, IntPtr.Zero, IntPtr.Zero, false)) WaitForSingleObject(temporizador, 1000);
        else Thread.Sleep(ms);
    }

    public static void CerrarTemporizador(IntPtr temporizador)
    {
        if (temporizador == IntPtr.Zero) timeEndPeriod(1);
        else CloseHandle(temporizador);
    }
}
