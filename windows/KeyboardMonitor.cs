using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MedScribe {
    internal sealed class HoldKey {
        internal bool Pressed { get; private set; }
        internal event Action<bool> Changed;
        internal bool Handle(bool down, bool enabled) {
            if (down) {
                if (Pressed) return true;
                if (!enabled) return false;
                Pressed = true;
                if (Changed != null) Changed(true);
                return true;
            }
            if (!Pressed) return false;
            Pressed = false;
            if (Changed != null) Changed(false);
            return true;
        }
    }
    internal sealed class KeyboardMonitor : IDisposable {
        private delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);
        [StructLayout(LayoutKind.Sequential)] private struct KeyData { public uint key, scan, flags, time; public UIntPtr extra; }
        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int type, HookProc callback, IntPtr module, uint thread);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto)] private static extern IntPtr GetModuleHandle(string module);
        private readonly HookProc callback;
        private readonly HoldKey key = new HoldKey();
        private IntPtr hook;
        internal bool Enabled { get; set; }
        internal event Action<bool> Changed;
        internal KeyboardMonitor() {
            callback = OnKey;
            key.Changed += delegate(bool down) { if (Changed != null) Changed(down); };
        }
        internal void Start() {
            using (var process = Process.GetCurrentProcess())
            using (var module = process.MainModule) hook = SetWindowsHookEx(13, callback, GetModuleHandle(module.ModuleName), 0);
            if (hook == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "Right Alt could not be registered. The Record button is still available.");
        }
        private IntPtr OnKey(int code, IntPtr message, IntPtr pointer) {
            if (code >= 0) {
                var data = (KeyData)Marshal.PtrToStructure(pointer, typeof(KeyData));
                long msg = message.ToInt64();
                if (data.key == 0xA5 && (data.flags & 0x10) == 0 && (msg == 0x100 || msg == 0x104 || msg == 0x101 || msg == 0x105)) {
                    if (key.Handle(msg == 0x100 || msg == 0x104, Enabled)) return new IntPtr(1);
                }
            }
            return CallNextHookEx(hook, code, message, pointer);
        }
        public void Dispose() { Enabled = false; if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
    }
}
