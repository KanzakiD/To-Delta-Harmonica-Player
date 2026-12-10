using System.Runtime.InteropServices;

namespace DeltaHarmonica.Input;

/// <summary>
/// 向系统注入键鼠事件（SendInput）。
/// 键盘用扫描码发送——游戏（UE/Unity）走 Raw Input 读的就是扫描码，比只发虚拟键可靠。
/// 鼠标左/中/右键用于口琴的降八度 / 升半音 / 升八度修饰。
/// </summary>
public static class InputSender
{
    private const uint INPUT_KEYBOARD = 1;
    private const uint INPUT_MOUSE = 0;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const uint KEYEVENTF_SCANCODE = 0x0008;

    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
    private const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
    private const uint MOUSEEVENTF_MIDDLEUP = 0x0040;

    public const int MouseLeft = 0;
    public const int MouseMiddle = 1;
    public const int MouseRight = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint uCode, uint uMapType);

    [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
    public static extern uint TimeBeginPeriod(uint uPeriod);

    [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
    public static extern uint TimeEndPeriod(uint uPeriod);

    /// <summary>口琴 8 个音符键的虚拟键码。</summary>
    public static ushort VirtualKeyOf(char key) => key switch
    {
        'Z' => 0x5A,
        'X' => 0x58,
        'C' => 0x43,
        'V' => 0x56,
        'B' => 0x42,
        'N' => 0x4E,
        'M' => 0x4D,
        ',' => 0xBC,
        _ => 0,
    };

    // 记录"我们真的按下过什么"。没有按下过的东西，绝不对系统发抬起事件。
    // 原因：向桌面/资源管理器注入一次鼠标右键抬起，会当场弹出右键菜单——
    // 程序启动时如果无条件 ReleaseAll()，用户就会看到鼠标位置冒出一个右键菜单。
    private static readonly HashSet<char> PressedKeys = [];
    private static readonly bool[] PressedButtons = new bool[3];
    private static readonly object StateGate = new();

    /// <summary>累计真正发出去的输入事件数（0 表示一次都没碰过系统）。</summary>
    public static int SentCount { get; private set; }

    public static void Key(char key, bool up)
    {
        var vk = VirtualKeyOf(key);
        if (vk == 0) return;
        var scan = (ushort)MapVirtualKey(vk, 0);
        var flags = KEYEVENTF_SCANCODE | (up ? KEYEVENTF_KEYUP : 0);
        var input = new INPUT
        {
            type = INPUT_KEYBOARD,
            U = new InputUnion
            {
                ki = new KEYBDINPUT { wVk = 0, wScan = scan, dwFlags = flags, time = 0, dwExtraInfo = IntPtr.Zero },
            },
        };
        SendInput(1, [input], Marshal.SizeOf<INPUT>());

        lock (StateGate)
        {
            if (up) PressedKeys.Remove(key);
            else PressedKeys.Add(key);
            SentCount++;
        }
    }

    public static void Mouse(int button, bool up)
    {
        uint flag = button switch
        {
            MouseLeft => up ? MOUSEEVENTF_LEFTUP : MOUSEEVENTF_LEFTDOWN,
            MouseMiddle => up ? MOUSEEVENTF_MIDDLEUP : MOUSEEVENTF_MIDDLEDOWN,
            MouseRight => up ? MOUSEEVENTF_RIGHTUP : MOUSEEVENTF_RIGHTDOWN,
            _ => 0,
        };
        if (flag == 0) return;
        var input = new INPUT
        {
            type = INPUT_MOUSE,
            U = new InputUnion
            {
                mi = new MOUSEINPUT { dwFlags = flag, dwExtraInfo = IntPtr.Zero },
            },
        };
        SendInput(1, [input], Marshal.SizeOf<INPUT>());

        lock (StateGate)
        {
            PressedButtons[button] = !up;
            SentCount++;
        }
    }

    /// <summary>是否还有按键/鼠标键处于按下状态。</summary>
    public static bool HasHeld
    {
        get
        {
            lock (StateGate)
            {
                return PressedKeys.Count > 0 || PressedButtons[0] || PressedButtons[1] || PressedButtons[2];
            }
        }
    }

    /// <summary>松开全部"我们按下过"的口琴按键与修饰键（停止/异常时调用）。没按过就什么都不发。</summary>
    public static void ReleaseAll()
    {
        char[] keys;
        bool[] buttons;
        lock (StateGate)
        {
            keys = PressedKeys.ToArray();
            buttons = (bool[])PressedButtons.Clone();
            PressedKeys.Clear();
            Array.Clear(PressedButtons);
        }

        foreach (var k in keys) Key(k, true);
        if (buttons[MouseLeft]) Mouse(MouseLeft, true);
        if (buttons[MouseMiddle]) Mouse(MouseMiddle, true);
        if (buttons[MouseRight]) Mouse(MouseRight, true);
    }

    public static bool IsElevated()
    {
        try
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var principal = new System.Security.Principal.WindowsPrincipal(identity);
            return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }
}
