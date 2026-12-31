using System;
using System.Threading;

namespace WeTypeBridge {
    // An existing instance receives a single "open settings" signal, never a command or a path.
    internal sealed class Session : IDisposable {
        internal const string BackgroundArg = "--background";
        internal const string Instance = @"Local\CodexWeTypeSpaceHelper_d48a69a4";
        readonly EventWaitHandle request;
        readonly Mutex instance;
        internal readonly bool First;
        internal readonly bool Background;

        internal static bool IsBackground(string[] args) {
            return args.Length == 1 && String.Equals(args[0], BackgroundArg, StringComparison.OrdinalIgnoreCase);
        }

        internal Session(string name, string[] args) {
            Background = IsBackground(args);
            bool ownsEvent, first;
            request = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".ShowSettings", out ownsEvent);
            instance = new Mutex(true, name, out first);
            First = first;
            if (!Background) request.Set();
            Legacy = !first && ownsEvent;
        }
        internal readonly bool Legacy;
        internal bool ShowRequested() { return First && request.WaitOne(0); }
        public void Dispose() {
            if (First) instance.ReleaseMutex();
            instance.Dispose();
            request.Dispose();
        }
    }

    internal static class Preferences {
        internal static string[] Encode(bool automatic, bool prepareOnly) {
            return new[] { "automatic=" + automatic, "prepareOnly=" + prepareOnly };
        }
        internal static bool Read(string[] lines, string key, bool fallback) {
            foreach (string line in lines) {
                bool result;
                string prefix = key + "=";
                if (line.StartsWith(prefix, StringComparison.Ordinal) &&
                    Boolean.TryParse(line.Substring(prefix.Length), out result)) return result;
            }
            return fallback;
        }
        internal static bool OwnsShortcut(string path, string args, string current) {
            return String.Equals(path, current, StringComparison.OrdinalIgnoreCase) &&
                (String.IsNullOrEmpty(args) || String.Equals(args, Session.BackgroundArg, StringComparison.OrdinalIgnoreCase));
        }
    }
}
