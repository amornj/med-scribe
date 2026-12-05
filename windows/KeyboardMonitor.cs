using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MedScribe {
    internal sealed class DictationKeys {
        private readonly HashSet<int> pressed = new HashSet<int>();
        private int owner;
        internal event Action<SpeechLanguage, bool> Changed;
        internal bool Handle(int key, bool down, bool enabled) {
            if (key != 0xA5 && key != 0xA3) return false;
            SpeechLanguage language = key == 0xA5 ? SpeechLanguage.Thai : SpeechLanguage.English;
            if (down) {
                if (pressed.Contains(key)) return true;
                if (!enabled) return false;
                pressed.Add(key);
                if (owner == 0) { owner = key; if (Changed != null) Changed(language, true); }
                return true;
            }
            if (!pressed.Remove(key)) return false;
            if (owner == key) { owner = 0; if (Changed != null) Changed(language, false); }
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
        private readonly DictationKeys keys = new DictationKeys();
        private IntPtr hook;
        internal bool Enabled { get; set; }
        internal bool ThaiEnabled { get; set; }
        internal bool EnglishEnabled { get; set; }
        internal event Action<SpeechLanguage, bool> Changed;
        internal KeyboardMonitor() {
            callback = OnKey;
            keys.Changed += delegate(SpeechLanguage language, bool down) { if (Changed != null) Changed(language, down); };
        }
        internal void Start() {
            using (var process = Process.GetCurrentProcess())
            using (var module = process.MainModule) hook = SetWindowsHookEx(13, callback, GetModuleHandle(module.ModuleName), 0);
            if (hook == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "Right Alt / Right Ctrl could not be registered. The Record button is still available.");
        }
        private IntPtr OnKey(int code, IntPtr message, IntPtr pointer) {
            if (code >= 0) {
                var data = (KeyData)Marshal.PtrToStructure(pointer, typeof(KeyData));
                long msg = message.ToInt64();
                if ((data.key == 0xA5 || data.key == 0xA3) && (data.flags & 0x10) == 0 && (msg == 0x100 || msg == 0x104 || msg == 0x101 || msg == 0x105)) {
                    bool available = data.key == 0xA5 ? ThaiEnabled : EnglishEnabled;
                    if (keys.Handle((int)data.key, msg == 0x100 || msg == 0x104, Enabled && available)) return new IntPtr(1);
                }
            }
            return CallNextHookEx(hook, code, message, pointer);
        }
        public void Dispose() { Enabled = false; if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
    }
}
