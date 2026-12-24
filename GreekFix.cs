// GreekFix - διορθώνει λέξεις που γράφτηκαν με λάθος πληκτρολόγιο (EL <-> EN).
// Όλα γίνονται στη μνήμη: τίποτα από όσα πληκτρολογούνται δεν γράφεται σε αρχείο ούτε στέλνεται κάπου.
// Εξαίρεση: το exceptions.txt, με λέξεις των οποίων τη διόρθωση ο χρήστης αναίρεσε δύο φορές.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("GreekFix")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace GreekFix
{
    // ---------- Windows spell checker (COM) ----------
    [ComImport, Guid("8E018A9D-2415-4677-BF08-794EA61F94BB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISpellCheckerFactory
    {
        [return: MarshalAs(UnmanagedType.IUnknown)] object SupportedLanguages();
        [return: MarshalAs(UnmanagedType.Bool)] bool IsSupported([MarshalAs(UnmanagedType.LPWStr)] string lang);
        ISpellChecker CreateSpellChecker([MarshalAs(UnmanagedType.LPWStr)] string lang);
    }
    [ComImport, Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISpellChecker
    {
        [return: MarshalAs(UnmanagedType.LPWStr)] string LanguageTag();
        IEnumSpellingError Check([MarshalAs(UnmanagedType.LPWStr)] string text);
        [PreserveSig] int Suggest([MarshalAs(UnmanagedType.LPWStr)] string word,
            out System.Runtime.InteropServices.ComTypes.IEnumString value);
    }
    [ComImport, Guid("803E3BD4-2828-4410-8290-418D1D73C762"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumSpellingError
    {
        [PreserveSig] int Next(out IntPtr error);
    }

    public class Speller
    {
        readonly List<ISpellChecker> checkers = new List<ISpellChecker>();
        readonly Dictionary<string, int> cache = new Dictionary<string, int>();

        public Speller(params string[] langs)
        {
            var f = (ISpellCheckerFactory)Activator.CreateInstance(
                Type.GetTypeFromCLSID(new Guid("7AB36653-1796-484B-BDFA-E74F1DB7C1DC")));
            foreach (var l in langs) if (f.IsSupported(l)) checkers.Add(f.CreateSpellChecker(l));
            if (checkers.Count == 0) throw new Exception("Δεν υπάρχει ορθογράφος των Windows για: " + string.Join(", ", langs));
        }

        // Αγνοεί τόνους και αποστρόφους
        static string Fold(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s.Normalize(NormalizationForm.FormD))
                if (char.IsLetter(c)) sb.Append(c == 'ς' ? 'σ' : c);
            return sb.ToString();
        }

        // 3 = ακριβής λέξη, 2 = λείπει μόνο τόνος/απόστροφος, 1 = υπάρχει μόνο ως κύριο όνομα (kai -> Kai), 0 = άγνωστη
        public int Score(string word)
        {
            if (word == word.ToUpperInvariant()) word = word.ToLowerInvariant();
            int r;
            if (cache.TryGetValue(word, out r)) return r;
            if (checkers.Any(c => Exact(c, word))) r = 3;
            else if (Accented(word).Any(v => checkers.Any(c => Exact(c, v)))) r = 2;
            else if (word.Length > 2) r = checkers.Max(c => Near(c, word));
            if (cache.Count > 5000) cache.Clear();
            cache[word] = r;
            return r;
        }

        // Άτονη ελληνική λέξη -> όλες οι πιθανές θέσεις του τόνου (εχω -> έχω, εχώ)
        static IEnumerable<string> Accented(string w)
        {
            const string from = "αεηιουωΑΕΗΙΟΥΩ", to = "άέήίόύώΆΈΉΊΌΎΏ";
            if (w.Any(c => to.IndexOf(c) >= 0)) yield break;
            for (int i = 0; i < w.Length; i++)
            {
                int j = from.IndexOf(w[i]);
                if (j >= 0) yield return w.Substring(0, i) + to[j] + w.Substring(i + 1);
            }
        }

        static bool Exact(ISpellChecker c, string w)
        {
            IntPtr e;
            int hr = c.Check(w).Next(out e);
            if (e != IntPtr.Zero) Marshal.Release(e);
            return hr != 0;
        }

        // "καλημερα" -> ο ορθογράφος προτείνει "καλημέρα" -> ίδια λέξη χωρίς τόνο, άρα έγκυρη
        static int Near(ISpellChecker c, string w)
        {
            System.Runtime.InteropServices.ComTypes.IEnumString en;
            if (c.Suggest(w, out en) < 0 || en == null) return 0;
            string f = Fold(w), fl = f.ToLowerInvariant();
            int best = 0;
            var a = new string[1];
            for (int i = 0; i < 8 && en.Next(1, a, IntPtr.Zero) == 0; i++)
            {
                string g = Fold(a[0]);
                if (g == f) return 2;
                if (g.ToLowerInvariant() == fl) best = 1;
            }
            return best;
        }
    }

    // ---------- Keys -> text ----------
    public struct Key
    {
        public int Vk; public bool Shift, Upper; public char Other; // Other: σύμβολο, ίδιο και στις δύο γλώσσες
    }

    public static class Keys2
    {
        const string En = "abcdefghijklmnopqrstuvwxyz";
        const string El = "αβψδεφγηιξκλμνοπ;ρστθωςχυζ";
        public const int Oem1 = 0xBA;

        public static bool IsText(int vk) { return (vk >= 'A' && vk <= 'Z') || vk == Oem1; }

        public static string Text(IEnumerable<Key> keys, bool greek)
        {
            var sb = new StringBuilder();
            char dead = '\0';
            foreach (var k in keys)
            {
                char c;
                if (k.Vk == Oem1)
                {
                    if (!greek) { sb.Append(k.Shift ? ':' : ';'); continue; }
                    if (dead != '\0') { sb.Append(dead); }
                    dead = k.Shift ? '¨' : '΄';
                    continue;
                }
                if (k.Vk >= 'A' && k.Vk <= 'Z')
                {
                    c = (greek ? El : En)[k.Vk - 'A'];
                    if (greek && k.Vk == 'Q') c = k.Shift ? ':' : ';';
                    else if (greek && k.Vk == 'W' && k.Shift)
                    {
                        if (dead != '\0') sb.Append(dead);
                        dead = '΅'; continue;
                    }
                    else if (k.Upper && c != 'ς') c = char.ToUpperInvariant(c);
                }
                else c = k.Other;

                if (dead != '\0')
                {
                    string marks = dead == '΄' ? "\u0301" : dead == '¨' ? "\u0308" : "\u0308\u0301";
                    string comp = (c + marks).Normalize(NormalizationForm.FormC);
                    if (comp.Length == 1) c = comp[0]; else sb.Append(dead);
                    dead = '\0';
                }
                sb.Append(c);
            }
            if (dead != '\0') sb.Append(dead);
            return sb.ToString();
        }

        public static bool EndsDead(IList<Key> keys)
        {
            if (keys.Count == 0) return false;
            var k = keys[keys.Count - 1];
            return k.Vk == Oem1 || (k.Vk == 'W' && k.Shift);
        }
    }

    // ---------- Decision ----------
    public class Fix
    {
        public List<Key> Keys = new List<Key>(); public string Old, New; public bool ToGreek;
        public string Word;  // η λέξη χωρίς στίξη, για τις εξαιρέσεις. null = δεν μετράει ως αναίρεση λέξης
        public bool Mixed;   // το Old έχει και τις δύο γλώσσες, άρα δεν ξαναγράφεται με τα ίδια πλήκτρα
    }

    // Μετράει τις αναιρέσεις κάθε λέξης, χωρίς να ξεχωρίζει κεφαλαία
    public class UndoCounter
    {
        readonly Dictionary<string, int> n = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        // true από τη δεύτερη αναίρεση: η λέξη δεν πρέπει να διορθωθεί ξανά
        public bool Add(string word) { int c; n.TryGetValue(word, out c); n[word] = ++c; return c >= 2; }
    }

    public class Detector
    {
        class Token { public string Cur, Oth; public List<Key> Keys; }
        // Φράση που άρχισε με αμφίσημες ελληνικές λέξεις και συνέχισε με αγγλική ("το email").
        // Old = όπως φαίνεται στην οθόνη, New = όπως θα ήταν αν όλη η φράση είναι αγγλική
        class Phrase
        {
            public string Old = "", New = ""; public List<Key> Keys = new List<Key>(); public int Words;
            public void Add(string old, string neu, IEnumerable<Key> keys)
            {
                Old += old + " "; New += neu + " "; Words++;
                Keys.AddRange(keys); Keys.Add(new Key { Vk = 0x20, Other = ' ' });
            }
        }
        readonly Speller el, en;
        // Πολύ συχνές ελληνικές λέξεις που ο αγγλικός ορθογράφος δέχεται, ενώ δεν είναι κανονικά αγγλικά
        static readonly HashSet<string> NotEnglish = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "kai", "apo", "kala", "kati", "panta", "gramma", "ths", "thn", "sthn", "moy" };
        public readonly HashSet<string> Ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // χωρίς στίξη
        readonly List<Token> run = new List<Token>(); // αμφίσημες λέξεις στην αρχή της φράσης
        bool runOk = true;
        Phrase mixed;

        public Detector(Speller el, Speller en) { this.el = el; this.en = en; }

        // Φορτώνει τα λεξικά από πριν, ώστε να μην αργήσει η πρώτη λέξη
        public void Warm() { el.Score("καλημερα"); en.Score("helllo"); }
        public void ResetRun() { run.Clear(); runOk = true; mixed = null; }
        public void BreakRun() { run.Clear(); runOk = false; mixed = null; }
        // Τέλος πρότασης = νέα αρχή, αλλιώς η φράση δεν αλλάζει πια αναδρομικά
        void EndRun(string cur) { if (".!?;".IndexOf(cur[cur.Length - 1]) >= 0) ResetRun(); else BreakRun(); }

        // before = το κείμενο ως τον κέρσορα, από έναν χαρακτήρα πριν από τη λέξη.
        // true μόνο αν η λέξη είναι σίγουρα συνέχεια άλλου κειμένου ("https://site.gr/kai")
        public static bool IsGlued(string before, string word)
        {
            if (before == null || before.Length != word.Length + 1 || !before.EndsWith(word, StringComparison.Ordinal)) return false;
            return char.IsLetterOrDigit(before[0]) || "/\\@#._-:=&?%+~".IndexOf(before[0]) >= 0;
        }

        static string Core(string s, bool greek)
        {
            s = s.TrimEnd('.', ',', '!', '?', ';', ':', ')', '"', '\'', '»', '…');
            s = s.TrimStart('(', '"', '\'', '«');
            if (greek) s = s.TrimStart(';', ':');
            return s;
        }
        static bool Wordy(string s)
        {
            return s.Length > 0 && char.IsLetter(s[0]) && s.All(c => char.IsLetter(c) || c == '\'');
        }

        // Καλείται όταν τελειώσει μια λέξη. null = καμία διόρθωση.
        public Fix Word(IList<Key> keys, bool greek)
        {
            if (keys.Count == 0) { return null; }
            var was = greek ? null : mixed; mixed = null;
            string cur = Keys2.Text(keys, greek), oth = Keys2.Text(keys, !greek);
            // Εκκρεμής τόνος στο τέλος: δεν ξέρουμε τι θα εμφανιστεί στην οθόνη
            if (greek && Keys2.EndsDead(keys)) { BreakRun(); return null; }
            string cc = Core(cur, greek), oc = Core(oth, !greek);
            if (cc.Length == 0 || oc.Length == 0 || Ignored.Contains(cc)) { BreakRun(); return null; }

            int so = Wordy(oc) && (greek || (oth[0] != ';' && oth[0] != ':')) ? (greek ? en : el).Score(oc) : 0;
            if (so == 0)
            {
                // Δεύτερη καθαρά αγγλική λέξη: τελικά όλη η φράση ήταν αγγλική, άρα αλλάζει και η αρχή της
                Fix whole = null;
                if (was != null && Wordy(cc) && en.Score(cc) >= 2)
                {
                    whole = new Fix { Mixed = true, Old = was.Old + cur, New = was.New + cur, Keys = was.Keys };
                    whole.Keys.AddRange(keys);
                }
                EndRun(cur);
                return whole;
            }
            int sc = Wordy(cc) ? (greek ? el : en).Score(cc) : 0;
            if (!greek && NotEnglish.Contains(cc)) sc = 0;
            bool curOk = sc >= 2 || (sc == 1 && so < 3);

            int letters = oc.Count(char.IsLetter);
            // Κοντές λέξεις και ακρωνύμια είναι πολύ αδύναμη ένδειξη από μόνα τους
            bool weak = letters <= 2 || (letters <= 4 && oc == oc.ToUpperInvariant());
            if (curOk || weak)
            {
                if (was != null && was.Words < 8) { was.Add(cur, cur, keys); mixed = was; }
                if (!runOk) { if (".!?".IndexOf(cur[cur.Length - 1]) >= 0) ResetRun(); }
                else { if (run.Count >= 6) BreakRun(); else run.Add(new Token { Cur = cur, Oth = oth, Keys = keys.ToList() }); }
                return null;
            }

            var pre = runOk ? run : new List<Token>();
            Phrase start = null;
            if (greek && pre.Count > 0)
            {
                // Αγγλική λέξη μέσα σε ελληνική φράση ("το email"): αλλάζει μόνο αυτή, εκτός αν ακολουθήσει κι άλλη
                start = new Phrase();
                foreach (var t in pre) start.Add(t.Cur, t.Oth, t.Keys);
                start.Add(oth, oth, keys);
                pre = new List<Token>();
            }

            var f = new Fix { ToGreek = !greek, Word = cc };
            f.Old = string.Concat(pre.Select(t => t.Cur + " ")) + cur;
            f.New = string.Concat(pre.Select(t => t.Oth + " ")) + oth;
            foreach (var t in pre) { f.Keys.AddRange(t.Keys); f.Keys.Add(new Key { Vk = 0x20, Other = ' ' }); }
            f.Keys.AddRange(keys);
            BreakRun();
            if (".!?".IndexOf(cur[cur.Length - 1]) < 0) mixed = start;
            return f;
        }
    }

    // Ο ορθογράφος είναι COM εκτός διεργασίας και δεν επιτρέπεται να κληθεί μέσα από keyboard hook
    // (RPC_E_CANTCALLOUT_ININPUTSYNCCALL). Γι' αυτό όλα τα της αναγνώρισης ζουν σε δικό τους νήμα.
    public class Brain
    {
        readonly System.Collections.Concurrent.BlockingCollection<Action> q = new System.Collections.Concurrent.BlockingCollection<Action>();
        Detector det;
        public string LastError = "";

        public Brain(IEnumerable<string> ignored)
        {
            Exception fail = null;
            var ready = new ManualResetEvent(false);
            var t = new Thread(delegate()
            {
                try
                {
                    det = new Detector(new Speller("el-GR"), new Speller("en-US", "en-GB"));
                    foreach (var w in ignored) det.Ignored.Add(w);
                    det.Warm();
                }
                catch (Exception ex) { fail = ex; }
                ready.Set();
                if (fail != null) return;
                foreach (var a in q.GetConsumingEnumerable())
                    try { a(); } catch (Exception ex) { LastError = ex.GetType().Name + ": " + ex.Message; }
            });
            t.IsBackground = true; t.SetApartmentState(ApartmentState.MTA); t.Start();
            ready.WaitOne();
            if (fail != null) throw new Exception(fail.Message, fail);
        }

        public void ResetRun() { q.Add(delegate { det.ResetRun(); }); }
        public void BreakRun() { q.Add(delegate { det.BreakRun(); }); }
        public void Ignore(string w) { q.Add(delegate { det.Ignored.Add(w); }); }

        // Αν αργήσει, καμία διόρθωση: το hook δεν πρέπει να καθυστερεί το πληκτρολόγιο
        public Fix Word(List<Key> keys, bool greek, int ms)
        {
            Fix f = null;
            var done = new ManualResetEvent(false);
            q.Add(delegate { try { f = det.Word(keys, greek); } finally { done.Set(); } });
            return done.WaitOne(ms) ? f : null;
        }
    }

    // ---------- Native ----------
    static class N
    {
        public delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] public struct KBD { public int vk, scan, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit, Size = 40)] public struct INPUT { [FieldOffset(0)] public int type; [FieldOffset(8)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] public struct GUITHREADINFO { public int cb, flags; public IntPtr active, focus, capture, menu, move, caret; public int l, t, r, b; }

        [DllImport("user32", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint tid);
        [DllImport("user32")] public static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32")] public static extern IntPtr CallNextHookEx(IntPtr h, int c, IntPtr w, IntPtr l);
        [DllImport("user32")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32")] public static extern short GetKeyState(int vk);
        [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32")] public static extern IntPtr GetKeyboardLayout(uint tid);
        [DllImport("user32")] public static extern int GetKeyboardLayoutList(int n, IntPtr[] list);
        [DllImport("user32")] public static extern bool GetGUIThreadInfo(uint tid, ref GUITHREADINFO g);
        [DllImport("user32")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32", SetLastError = true)] public static extern uint SendInput(uint n, INPUT[] i, int size);
        [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int ToUnicodeEx(uint vk, uint sc, byte[] st, StringBuilder sb, int n, uint fl, IntPtr hkl);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string s);
        [DllImport("user32")] public static extern uint MapVirtualKey(uint c, uint t);
        [DllImport("user32")] public static extern bool DestroyIcon(IntPtr h);

        public static bool Down(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }
        public static int Lang(IntPtr hkl) { return (int)(hkl.ToInt64() & 0x3FF); } // primary language
    }

    // ---------- Keyboard engine ----------
    public class Engine : IDisposable
    {
        const int GREEK = 0x08, ENGLISH = 0x09;
        static readonly IntPtr Tag = new IntPtr(0x47464958), Replay = new IntPtr(0x47464959);
        public static int Pace = 5; // ms ανάμεσα στα πλήκτρα της διόρθωσης

        // Όσο γράφεται μια διόρθωση, τα πλήκτρα του χρήστη περιμένουν στην ουρά με τη σειρά τους
        // Keys = null: γράφεται ως κείμενο και όχι με τα ίδια πλήκτρα
        class Job { public IntPtr H, Top; public bool Greek; public int Del, Then, Clicks; public bool ThenShift; public string Text; public List<Key> Keys; }
        readonly object gate = new object();
        readonly Queue<Key> pending = new Queue<Key>();
        Job job; bool busy; int heldShift;
        readonly Brain det;
        readonly N.HookProc kp, mp;
        IntPtr kh, mh;
        readonly List<Key> buf = new List<Key>();
        bool dirty, bufGreek;
        List<Key> prev; bool prevGreek, prevDirty; // η προηγούμενη λέξη, αν ο χρήστης σβήσει το κενό και τη συνεχίσει
        FieldCheck check, lastCheck;
        volatile int clicks;
        IntPtr lastFocus;
        Fix undo; int undoTick; IntPtr undoFocus;
        readonly UndoCounter undone = new UndoCounter();

        public bool Enabled = true, AcceptInjected, FixOnEnter = true;
        // Κείμενο που είχε σβηστεί όταν διακόπηκε μια διόρθωση. Μένει μόνο στη μνήμη, ώστε να μπορεί να αντιγραφεί
        public volatile string Lost;
        public readonly HashSet<string> Excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public string LastApp = "", Status = "καμία λέξη ακόμη";
        public static string Diag = ""; // μόνο για τα τεστ: γιατί (δεν) έγινε η τελευταία διόρθωση
        public event Action<string> Learned;

        public Engine(Brain d)
        {
            det = d; kp = OnKey; mp = OnMouse;
            IntPtr m = N.GetModuleHandle(null);
            kh = N.SetWindowsHookEx(13, kp, m, 0);
            if (kh == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            mh = N.SetWindowsHookEx(14, mp, m, 0);
            lastCheck = new FieldCheck(null); // η πρώτη ερώτηση αργεί, ας γίνει πριν από την πρώτη λέξη
        }
        public void Dispose()
        {
            if (kh != IntPtr.Zero) N.UnhookWindowsHookEx(kh);
            if (mh != IntPtr.Zero) N.UnhookWindowsHookEx(mh);
            kh = mh = IntPtr.Zero;
        }

        public void Clear() { buf.Clear(); dirty = false; undo = null; prev = null; prevDirty = false; det.ResetRun(); }
        void Dirty() { buf.Clear(); dirty = true; undo = null; prev = null; prevDirty = false; det.BreakRun(); }

        IntPtr OnMouse(int code, IntPtr w, IntPtr l)
        {
            int m = w.ToInt32();
            if (code >= 0 && (m == 0x201 || m == 0x204 || m == 0x207)) { clicks++; Clear(); }
            return N.CallNextHookEx(mh, code, w, l);
        }

        // Διάγνωση: μόνο μετρητές και αποφάσεις, ποτέ λέξεις ή πλήκτρα
        public int CPhys, CInj, COwn, CWords; string err = ""; public string LastLang = "";
        public string LastError { get { return err + det.LastError; } }
        public string Summary()
        {
            return "physical=" + CPhys + " injected=" + CInj + " own=" + COwn + " words=" + CWords + " app=" + LastApp
                + " lang=" + LastLang + " busy=" + busy + " dirty=" + dirty + " status=" + Status + " | " + Diag + " error=" + LastError;
        }

        IntPtr OnKey(int code, IntPtr w, IntPtr l)
        {
            bool swallow = false;
            int m = w.ToInt32();
            if (code >= 0)
            {
                var k = (N.KBD)Marshal.PtrToStructure(l, typeof(N.KBD));
                bool down = m == 0x100 || m == 0x104, injected = (k.flags & 0x10) != 0;
                if (down) { if (k.extra == Tag || k.extra == Replay) COwn++; else if (injected) CInj++; else CPhys++; }
                if (k.extra == Tag) { }
                else if (k.extra == Replay || !injected || AcceptInjected)
                {
                    try { swallow = (k.extra != Replay && Hold(k, down)) || (down && Handle(k)); }
                    catch (Exception ex) { err = ex.GetType().Name + ": " + ex.Message; Clear(); }
                }
                else if (down) Dirty(); // άλλο πρόγραμμα πληκτρολόγησε κάτι
            }
            return swallow ? new IntPtr(1) : N.CallNextHookEx(kh, code, w, l);
        }

        // true = κρατάμε το πλήκτρο μέχρι να τελειώσει η διόρθωση που γράφεται τώρα
        bool Hold(N.KBD k, bool down)
        {
            lock (gate)
            {
                if (!busy) return false;
                if (k.vk == 0xA0 || k.vk == 0xA1 || k.vk == 0x10)
                {
                    heldShift = down ? (k.vk == 0x10 ? 0xA0 : k.vk) : 0;
                    return true;
                }
                if (!down || (k.vk >= 0x11 && k.vk <= 0x14) || (k.vk >= 0xA2 && k.vk <= 0xA5) || k.vk == 0x5B || k.vk == 0x5C) return false;
                if (N.Down(0x11) || N.Down(0x12) || N.Down(0x5B) || N.Down(0x5C)) return false;
                pending.Enqueue(new Key { Vk = k.vk, Shift = heldShift != 0 });
                return true;
            }
        }

        static IntPtr Focus(out uint tid, out uint pid)
        {
            IntPtr h = N.GetForegroundWindow();
            tid = N.GetWindowThreadProcessId(h, out pid);
            var g = new N.GUITHREADINFO(); g.cb = Marshal.SizeOf(g);
            if (N.GetGUIThreadInfo(0, ref g) && g.focus != IntPtr.Zero)
            {
                h = g.focus; tid = N.GetWindowThreadProcessId(h, out pid);
            }
            return h;
        }

        bool Handle(N.KBD k)
        {
            int vk = k.vk;
            // Modifiers: δεν αλλάζουν κάτι
            if ((vk >= 0x10 && vk <= 0x12) || vk == 0x14 || (vk >= 0xA0 && vk <= 0xA5) || vk == 0x5B || vk == 0x5C) return false;

            uint tid, pid;
            IntPtr h = Focus(out tid, out pid);
            if (h != lastFocus)
            {
                Clear(); lastFocus = h;
                try { using (var p = Process.GetProcessById((int)pid)) LastApp = p.ProcessName; } catch { LastApp = ""; }
            }
            if (!Enabled || Excluded.Contains(LastApp)) { Clear(); Status = Enabled ? "εξαιρείται" : "σε παύση"; return false; }

            if (N.Down(0x11) || N.Down(0x12) || N.Down(0x5B) || N.Down(0x5C))
            {
                // AltGr γράφει χαρακτήρα και το Ctrl+V κείμενο: ό,τι ακολουθεί μπορεί να είναι συνέχειά του.
                // Οι υπόλοιπες συντομεύσεις δεν γράφουν
                if (N.Down(0x11) && (N.Down(0x12) || vk == 'V')) Dirty(); else Clear();
                return false;
            }

            IntPtr hkl = N.GetKeyboardLayout(tid);
            int lang = N.Lang(hkl);
            LastLang = hkl.ToInt64().ToString("X");
            if (lang != GREEK && lang != ENGLISH) { Clear(); return false; }
            bool greek = lang == GREEK;

            if (vk == 0x08) return Backspace(h);
            undo = null;

            if (vk == 0x20 || vk == 0x0D) return Boundary(vk, h, greek);
            if (vk == 0x2D && N.Down(0x10)) { Dirty(); return false; } // Shift+Insert = επικόλληση
            if (vk == 0x09 || vk == 0x1B || (vk >= 0x21 && vk <= 0x28) || vk == 0x2D || vk == 0x2E) { Clear(); return false; }
            if (vk >= 0x70 && vk <= 0x87) return false; // F-keys
            if (dirty) return false;

            if (buf.Count == 0) { bufGreek = greek; StartCheck(); }
            else if (bufGreek != greek) { Dirty(); return false; } // άλλαξε γλώσσα μέσα στη λέξη

            bool shift = N.Down(0x10), caps = (N.GetKeyState(0x14) & 1) != 0;
            var key = new Key { Vk = vk, Shift = shift, Upper = shift ^ caps };
            if (!Keys2.IsText(vk))
            {
                var st = new byte[256]; if (shift) st[0x10] = 0x80;
                var sb = new StringBuilder(8);
                if (N.ToUnicodeEx((uint)vk, (uint)k.scan, st, sb, 8, 4, hkl) != 1 || char.IsControl(sb[0])) { Dirty(); return false; }
                key.Other = sb[0];
            }
            buf.Add(key);
            if (buf.Count > 40) Dirty();
            return false;
        }

        bool Backspace(IntPtr h)
        {
            var u = undo; undo = null;
            if (u != null && h == undoFocus && Environment.TickCount - undoTick < 5000)
            {
                // Backspace αμέσως μετά από διόρθωση = αναίρεση
                Replace(h, u.Mixed ? u.ToGreek : !u.ToGreek, u.New.Length + 1, u.Old, u.Mixed ? null : u.Keys, 0x20);
                // Η πρώτη αναίρεση μπορεί να ήταν τυχαία. Στη δεύτερη η λέξη εξαιρείται μόνιμα
                if (u.Word != null && undone.Add(u.Word)) { det.Ignore(u.Word); if (Learned != null) Learned(u.Word); }
                Clear(); det.BreakRun();
                return true;
            }
            if (dirty) return false;
            if (buf.Count == 0)
            {
                if (prevDirty) { Dirty(); return false; }
                var p = prev; prev = null;
                if (p == null) { Clear(); return false; } // σβήνει παλιό κείμενο
                // Έσβησε το κενό: ό,τι γράψει τώρα είναι συνέχεια της προηγούμενης λέξης
                buf.AddRange(p); bufGreek = prevGreek; det.BreakRun();
                return false;
            }
            // Ένα backspace σβήνει έναν χαρακτήρα οθόνης, που μπορεί να είναι δύο πλήκτρα (τόνος + φωνήεν)
            if (bufGreek && Keys2.EndsDead(buf)) { Dirty(); return false; }
            int len = Keys2.Text(buf, bufGreek).Length;
            do buf.RemoveAt(buf.Count - 1);
            while (buf.Count > 0 && (Keys2.Text(buf, bufGreek).Length >= len || (bufGreek && Keys2.EndsDead(buf))));
            return false;
        }

        // Συνολικός χρόνος (ms) που επιτρέπεται να περιμένει ένα πλήκτρο. Τα Windows αγνοούν ή αφαιρούν hooks που αργούν
        const int HookBudget = 260;

        bool Boundary(int vk, IntPtr h, bool greek)
        {
            CWords++;
            bool wasDirty = dirty, enter = vk == 0x0D;
            var keys = buf.ToList();
            buf.Clear(); dirty = false; prev = null; prevDirty = wasDirty && !enter;
            if (enter && !FixOnEnter) { det.ResetRun(); Status = "δεν διορθώνει στο Enter"; return false; }

            var sw = Stopwatch.StartNew();
            Func<int, int> left = max => Math.Max(0, Math.Min(max, HookBudget - (int)sw.ElapsedMilliseconds));

            // Πρώτα το πεδίο και μετά η λέξη: ένας κωδικός δεν πρέπει να φτάσει στον ορθογράφο
            Fix f = null; bool safe = true;
            if (wasDirty || keys.Count == 0 || bufGreek != greek) det.BreakRun();
            else
            {
                safe = check != null && check.Safe(left(100));
                if (safe) f = det.Word(keys, greek, left(120)); else det.BreakRun();
            }

            Diag = "app=" + LastApp + " greek=" + greek + " dirty=" + wasDirty + " safe=" + safe + " fix=" + (f != null);
            const string unsafeField = "πεδίο κωδικού ή άγνωστο πεδίο, δεν διορθώθηκε";
            Status = !safe ? unsafeField : f == null ? "δεν χρειάστηκε διόρθωση" : "διορθώθηκε";
            if (f != null)
            {
                // Το πεδίο μπορεί να άλλαξε όσο γραφόταν η λέξη
                var now = new FieldCheck(f.Old);
                if (!now.Safe(left(150))) { f = null; Status = unsafeField; }
                else if (now.Glued(left(100))) { f = null; Status = "συνέχεια άλλου κειμένου, δεν διορθώθηκε"; }
                Diag += " uia=" + sw.ElapsedMilliseconds + "ms applied=" + (f != null);
                if (f == null) det.BreakRun();
            }
            if (f != null)
            {
                Replace(h, f.ToGreek, f.Old.Length, f.New, f.Keys, vk);
                if (!enter) { undo = f; undoTick = Environment.TickCount; undoFocus = h; }
            }
            else if (safe && !wasDirty && !enter && keys.Count > 0) { prev = keys; prevGreek = bufGreek; }
            if (enter) det.ResetRun();
            return f != null;
        }

        // Ένας έλεγχος τη φορά: αν ο προηγούμενος δεν έχει απαντήσει, η λέξη μένει χωρίς διόρθωση
        void StartCheck() { check = lastCheck == null || lastCheck.Done ? (lastCheck = new FieldCheck(null)) : null; }

        // Ρωτάει τα Windows, σε άλλο νήμα, για το πεδίο που έχει την εστίαση. Ξεκινά με το πρώτο γράμμα της λέξης,
        // ώστε η απάντηση να είναι συνήθως έτοιμη στο τέλος της. Αν δεν προλάβουμε να μάθουμε, δεν διορθώνουμε.
        class FieldCheck
        {
            readonly ManualResetEvent known = new ManualResetEvent(false), looked = new ManualResetEvent(false);
            volatile bool password = true, glued;

            // word = τι πρέπει να υπάρχει ακριβώς πριν από τον κέρσορα, ή null αν δεν μας ενδιαφέρει
            public FieldCheck(string word)
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    AutomationElement e = null;
                    try { e = AutomationElement.FocusedElement; password = e.Current.IsPassword; }
                    catch (Exception ex) { Diag += " uiaError=" + ex.GetType().Name + ":" + ex.Message; }
                    known.Set();
                    try { glued = word != null && !password && Detector.IsGlued(Before(e, word.Length + 1), word); }
                    catch { } // δεν δίνουν όλα τα προγράμματα το κείμενό τους
                    looked.Set();
                });
            }
            public bool Done { get { return looked.WaitOne(0); } }
            public bool Safe(int ms) { return known.WaitOne(ms) && !password; }
            public bool Glued(int ms) { return looked.WaitOne(ms) && glued; }

            // Οι τελευταίοι n χαρακτήρες πριν από τον κέρσορα, ή null αν το πρόγραμμα δεν τους δίνει
            static string Before(AutomationElement e, int n)
            {
                object p;
                if (!e.TryGetCurrentPattern(TextPattern.Pattern, out p)) return null;
                var sel = ((TextPattern)p).GetSelection();
                if (sel == null || sel.Length != 1) return null;
                var r = sel[0].Clone();
                r.MoveEndpointByRange(TextPatternRangeEndpoint.End, r, TextPatternRangeEndpoint.Start);
                r.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -n);
                return r.GetText(n);
            }
        }

        static void Raw(List<N.INPUT> a, int vk, int scan, uint flags)
        {
            var i = new N.INPUT(); i.type = 1; i.ki.extra = Tag;
            i.ki.vk = (ushort)vk; i.ki.scan = (ushort)scan; i.ki.flags = flags;
            a.Add(i);
        }
        static void Tap(List<N.INPUT> a, int vk)
        {
            int sc = (int)N.MapVirtualKey((uint)vk, 0);
            Raw(a, vk, sc, 0); Raw(a, vk, sc, 2);
        }
        static void Send(List<N.INPUT> a) { N.SendInput((uint)a.Count, a.ToArray(), Marshal.SizeOf(typeof(N.INPUT))); }
        // Ακριβής παύση: το Thread.Sleep στα Windows 11 γίνεται ~15 ms για προγράμματα χωρίς ορατό παράθυρο
        static void Pause()
        {
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalMilliseconds < Pace) Thread.Yield();
        }
        static void SendKey(int vk, bool shift, IntPtr tag)
        {
            var a = new List<N.INPUT>();
            if (shift) { Raw(a, 0xA0, 0x2A, 0); Send(a); a.Clear(); Pause(); }
            Tap(a, vk);
            for (int i = 0; i < a.Count; i++) { var x = a[i]; x.ki.extra = tag; if (vk >= 0x21 && vk <= 0x2E) x.ki.flags |= 1; a[i] = x; }
            Send(a);
            Pause();
            if (shift) { a.Clear(); Raw(a, 0xA0, 0x2A, 2); Send(a); Pause(); }
        }

        void Replace(IntPtr h, bool greek, int del, string text, List<Key> keys, int thenVk)
        {
            lock (gate)
            {
                bool shift = N.Down(0x10);
                job = new Job { H = h, Top = N.GetForegroundWindow(), Greek = greek, Del = del, Text = text, Keys = keys, Then = thenVk, ThenShift = shift, Clicks = clicks };
                if (busy) return; // το νήμα τρέχει ήδη και θα την πάρει
                busy = true;
                heldShift = !shift ? 0 : N.Down(0xA1) ? 0xA1 : 0xA0;
            }
            new Thread(Work) { IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start();
        }

        void Work()
        {
            try
            {
                var a = new List<N.INPUT>();
                int hs; lock (gate) hs = heldShift;
                if (hs != 0) { Raw(a, hs, hs == 0xA1 ? 0x36 : 0x2A, 2); Send(a); a.Clear(); }
                while (true)
                {
                    Job j; Key k = new Key();
                    lock (gate)
                    {
                        j = job; job = null;
                        if (j == null)
                        {
                            if (pending.Count == 0)
                            {
                                if (heldShift != 0) { Raw(a, heldShift, heldShift == 0xA1 ? 0x36 : 0x2A, 0); }
                                busy = false; break;
                            }
                            k = pending.Dequeue();
                        }
                    }
                    if (j != null) Apply(j); else SendKey(k.Vk, k.Shift, Replay);
                }
                if (a.Count > 0) Send(a);
            }
            catch (Exception ex) { Debug.WriteLine(ex); lock (gate) { job = null; pending.Clear(); busy = false; } }
        }

        // Αλλάζει γλώσσα, σβήνει και ξαναπατάει τα ίδια πλήκτρα, ένα-ένα.
        // Όλα μαζί δεν γίνεται: το Notepad των Windows 11 χάνει ή επαναλαμβάνει χαρακτήρες.
        void Apply(Job j)
        {
            bool switched = Switch(j.H, j.Greek);
            Diag += " switched=" + switched;
            if (!OnTarget(j)) return;
            // Το '_' ακυρώνει τυχόν επιλεγμένη πρόταση αυτόματης συμπλήρωσης, ώστε τα backspace να μετράνε σωστά
            SendKey(0xBD, true, Tag);
            for (int i = 0; i <= j.Del; i++)
            {
                if (!OnTarget(j)) { if (i > 1) Lost = j.Text; return; } // το πρώτο backspace σβήνει μόνο το '_'
                SendKey(0x08, false, Tag);
            }
            if (switched && j.Keys != null)
                foreach (var k in j.Keys) { if (!OnTarget(j)) { Lost = j.Text; return; } SendKey(k.Vk, k.Shift, Tag); }
            else
                foreach (char c in j.Text)
                {
                    if (!OnTarget(j)) { Lost = j.Text; return; }
                    var a = new List<N.INPUT>(); Raw(a, 0, c, 4); Raw(a, 0, c, 6); Send(a); Pause();
                }
            if (OnTarget(j)) SendKey(j.Then, j.ThenShift, Tag);
        }

        // Γράφουμε ακόμη στο ίδιο πεδίο; Στους browsers όλα τα πεδία είναι ένα παράθυρο, γι' αυτό μετράνε και τα κλικ
        bool OnTarget(Job j)
        {
            if (N.GetForegroundWindow() != j.Top || clicks != j.Clicks) return false;
            var g = new N.GUITHREADINFO(); g.cb = Marshal.SizeOf(g);
            return j.H == j.Top || !N.GetGUIThreadInfo(0, ref g) || g.focus == IntPtr.Zero || g.focus == j.H;
        }

        // true μόνο αν το παράθυρο άλλαξε όντως γλώσσα
        static bool Switch(IntPtr h, bool greek)
        {
            int lang = greek ? GREEK : ENGLISH;
            IntPtr hkl = FindLayout(lang);
            if (hkl == IntPtr.Zero) return false;
            N.PostMessage(h, 0x50, IntPtr.Zero, hkl);
            uint pid, tid = N.GetWindowThreadProcessId(h, out pid);
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 80)
            {
                if (N.Lang(N.GetKeyboardLayout(tid)) == lang) return true;
                Thread.Sleep(2);
            }
            return false;
        }

        public static IntPtr FindLayout(int lang)
        {
            var l = new IntPtr[32];
            int n = N.GetKeyboardLayoutList(32, l);
            return l.Take(n).FirstOrDefault(x => N.Lang(x) == lang);
        }
    }

    // ---------- Tray ----------
    static class Program
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static readonly string Dir = AppDomain.CurrentDomain.BaseDirectory;
        static readonly string AppsFile = Path.Combine(Dir, "excluded-apps.txt");
        static readonly string WordsFile = Path.Combine(Dir, "exceptions.txt");
        static readonly string SettingsFile = Path.Combine(Dir, "settings.txt");

        static IEnumerable<string> Lines(string f)
        {
            return File.Exists(f) ? File.ReadAllLines(f).Select(x => x.Trim()).Where(x => x != "" && !x.StartsWith("#")) : new string[0];
        }

        static Icon MakeIcon(bool on)
        {
            using (var b = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(b))
            using (var br = new SolidBrush(on ? Color.FromArgb(20, 90, 200) : Color.Gray))
            using (var f = new Font("Segoe UI", 19, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.FillRectangle(br, 0, 0, 32, 32);
                g.DrawString("Aω", f, Brushes.White, -2, 2);
                IntPtr h = b.GetHicon();
                try { return (Icon)Icon.FromHandle(h).Clone(); } finally { N.DestroyIcon(h); }
            }
        }

        [STAThread]
        static void Main()
        {
            bool first;
            using (new Mutex(true, "GreekFix_single_instance", out first))
            {
                if (!first) { MessageBox.Show("Το GreekFix τρέχει ήδη (δες δίπλα στο ρολόι).", "GreekFix"); return; }
                Application.EnableVisualStyles();
                try { Run(); }
                catch (Exception ex) { MessageBox.Show("Το GreekFix δεν μπόρεσε να ξεκινήσει:\n" + ex.Message, "GreekFix"); }
            }
        }

        static void Run()
        {
            if (Engine.FindLayout(8) == IntPtr.Zero || Engine.FindLayout(9) == IntPtr.Zero)
                throw new Exception("Χρειάζονται και ελληνικό και αγγλικό πληκτρολόγιο στα Windows.");
            if (!File.Exists(AppsFile))
                File.WriteAllLines(AppsFile, new[] {
                    "# Προγράμματα όπου το GreekFix δεν διορθώνει (όνομα χωρίς .exe, ένα ανά γραμμή)",
                    "cmd", "powershell", "pwsh", "WindowsTerminal", "OpenConsole", "conhost", "putty", "mstsc",
                    "Code", "devenv", "KeePass", "KeePassXC", "1Password", "Bitwarden" }, Encoding.UTF8);

            var det = new Brain(Lines(WordsFile).ToList());

            using (var eng = new Engine(det))
            using (var on = MakeIcon(true))
            using (var off = MakeIcon(false))
            using (var tray = new NotifyIcon())
            {
                foreach (var a in Lines(AppsFile)) eng.Excluded.Add(a);
                eng.Learned += w => { try { File.AppendAllText(WordsFile, w + Environment.NewLine, Encoding.UTF8); } catch { } };

                var menu = new ContextMenuStrip();
                var mOn = new ToolStripMenuItem("Ενεργό") { Checked = true };
                Action toggle = delegate
                {
                    eng.Enabled = !eng.Enabled; eng.Clear();
                    mOn.Checked = eng.Enabled;
                    tray.Icon = eng.Enabled ? on : off;
                    tray.Text = eng.Enabled ? "GreekFix: ενεργό" : "GreekFix: σε παύση";
                };
                mOn.Click += delegate { toggle(); };
                tray.DoubleClick += delegate { toggle(); };

                var mApp = new ToolStripMenuItem();
                string app = "";
                mApp.Click += delegate
                {
                    if (!eng.Excluded.Remove(app)) eng.Excluded.Add(app);
                    File.WriteAllLines(AppsFile, eng.Excluded.OrderBy(x => x), Encoding.UTF8);
                };

                eng.FixOnEnter = !Lines(SettingsFile).Contains("enter=off");
                var mEnter = new ToolStripMenuItem("Διόρθωση και στο Enter") { Checked = eng.FixOnEnter };
                mEnter.Click += delegate
                {
                    eng.FixOnEnter = !eng.FixOnEnter; mEnter.Checked = eng.FixOnEnter;
                    try { File.WriteAllLines(SettingsFile, new[] { "enter=" + (eng.FixOnEnter ? "on" : "off") }, Encoding.UTF8); }
                    catch (Exception ex) { tray.ShowBalloonTip(5000, "Η ρύθμιση δεν αποθηκεύτηκε", ex.Message, ToolTipIcon.Warning); }
                };

                var mLost = new ToolStripMenuItem("Αντιγραφή κειμένου που δεν πρόλαβε να γραφτεί");
                mLost.Click += delegate
                {
                    string t = eng.Lost;
                    if (t == null) return;
                    try { Clipboard.SetText(t); eng.Lost = null; }
                    catch (Exception ex) { tray.ShowBalloonTip(5000, "Η αντιγραφή απέτυχε", ex.Message, ToolTipIcon.Warning); }
                };

                var mAuto = new ToolStripMenuItem("Εκκίνηση με τα Windows");
                string cmd = "\"" + Application.ExecutablePath + "\"";
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    var v = k == null ? null : k.GetValue("GreekFix") as string;
                    mAuto.Checked = v != null;
                    if (v != null && v != cmd) k.SetValue("GreekFix", cmd); // ο φάκελος μετακινήθηκε
                }
                mAuto.Click += delegate
                {
                    using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
                        if (mAuto.Checked) k.DeleteValue("GreekFix", false); else k.SetValue("GreekFix", cmd);
                    mAuto.Checked = !mAuto.Checked;
                };

                var mStat = new ToolStripMenuItem { Enabled = false };
                menu.Opening += delegate
                {
                    mStat.Text = "Τελευταία λέξη: " + eng.Status + (eng.LastApp == "" ? "" : " (" + eng.LastApp + ")");
                    mLost.Visible = eng.Lost != null;
                    app = eng.LastApp;
                    mApp.Visible = app != "" && app != "explorer";
                    mApp.Text = "Να μη διορθώνει στο " + app;
                    mApp.Checked = eng.Excluded.Contains(app);
                };
                menu.Items.AddRange(new ToolStripItem[] { mStat, mLost, new ToolStripSeparator(), mOn, mEnter, mApp, mAuto, new ToolStripSeparator(),
                    new ToolStripMenuItem("Έξοδος", null, delegate { Application.Exit(); }) });

                tray.ContextMenuStrip = menu; tray.Icon = on; tray.Text = "GreekFix: ενεργό"; tray.Visible = true;
                tray.ShowBalloonTip(5000, "Το GreekFix τρέχει", "Αν δεν βλέπεις το εικονίδιο Aω, πάτα το βελάκι ^ δίπλα στο ρολόι.", ToolTipIcon.Info);
                // Καταγραφή διάγνωσης μόνο αν υπάρχει το αρχείο diagnostics.log
                string log = Path.Combine(Dir, "diagnostics.log"), prev = "", told = null;
                using (var timer = new System.Windows.Forms.Timer { Interval = 1000 })
                {
                    timer.Tick += delegate
                    {
                        string lost = eng.Lost;
                        if (lost != null && !ReferenceEquals(lost, told))
                            tray.ShowBalloonTip(5000, "Μια διόρθωση διακόπηκε", "Δεξί κλικ στο εικονίδιο για να αντιγράψεις το κείμενο που σβήστηκε.", ToolTipIcon.Warning);
                        told = lost;
                        string x = eng.Summary();
                        if (x == prev || !File.Exists(log)) return;
                        prev = x;
                        try { File.AppendAllText(log, DateTime.Now.ToString("HH:mm:ss ") + x + Environment.NewLine, Encoding.UTF8); } catch { }
                    };
                    timer.Start();
                    Application.Run();
                }
                tray.Visible = false;
            }
        }
    }
}
