// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Drawing;

namespace Concilium;

/// <summary>Formato compatto degli eventi di mouse e tastiera che chi controlla manda a chi condivide.</summary>
public static class InputWire
{
    public const byte TMove = 1, TButton = 2, TWheel = 3, TKey = 4, TRelease = 5;

    /// <summary>Chi controlla rinuncia al controllo.</summary>
    public static byte[] Release() => new byte[] { TRelease };

    public static byte[] Move(ushort x, ushort y) => new byte[] { TMove, (byte)x, (byte)(x >> 8), (byte)y, (byte)(y >> 8) };
    public static byte[] Button(byte button, bool down, ushort x, ushort y) =>
        new byte[] { TButton, button, (byte)(down ? 1 : 0), (byte)x, (byte)(x >> 8), (byte)y, (byte)(y >> 8) };
    public static byte[] Wheel(short delta, bool horizontal, ushort x, ushort y) =>
        new byte[] { TWheel, (byte)(horizontal ? 1 : 0), (byte)delta, (byte)(delta >> 8), (byte)x, (byte)(x >> 8), (byte)y, (byte)(y >> 8) };
    public static byte[] Key(ushort vk, bool down, bool extended) =>
        new byte[] { TKey, (byte)vk, (byte)(vk >> 8), (byte)(down ? 1 : 0), (byte)(extended ? 1 : 0) };

    public static bool TryParse(byte[] d, out InputEvent ev)
    {
        ev = default;
        if (d.Length < 1) return false;
        switch (d[0])
        {
            case TMove when d.Length == 5:
                ev = new InputEvent(TMove, (ushort)(d[1] | d[2] << 8), (ushort)(d[3] | d[4] << 8), 0, false, 0, false, 0, false);
                return true;
            case TButton when d.Length == 7 && d[1] <= 2:
                ev = new InputEvent(TButton, (ushort)(d[3] | d[4] << 8), (ushort)(d[5] | d[6] << 8), d[1], d[2] == 1, 0, false, 0, false);
                return true;
            case TWheel when d.Length == 8:
                ev = new InputEvent(TWheel, (ushort)(d[4] | d[5] << 8), (ushort)(d[6] | d[7] << 8), 0, false, (short)(d[2] | d[3] << 8), d[1] == 1, 0, false);
                return true;
            case TKey when d.Length == 5:
                ev = new InputEvent(TKey, 0, 0, 0, d[3] == 1, 0, false, (ushort)(d[1] | d[2] << 8), d[4] == 1);
                return true;
        }
        return false;
    }
}

public readonly record struct InputEvent(byte Type, ushort X, ushort Y, byte Button, bool Down, short Delta, bool Horizontal, ushort Vk, bool Extended);

/// <summary>Quali tasti può premere chi controlla: tutto quello che serve per usare un programma, niente che esca dal programma o dal PC.</summary>
public static class KeyPolicy
{
    public static bool IsAllowedKey(int vk) =>
        vk is 0x08 or 0x09 or 0x0D or 0x14 or 0x1B or 0x2D or 0x2E or 0x91 or 0x90 or 0xE2
        || (vk >= 0x10 && vk <= 0x12)     // maiusc, ctrl, alt
        || (vk >= 0x20 && vk <= 0x28)     // spazio, pagina, fine, inizio, frecce
        || (vk >= 0x30 && vk <= 0x39)     // cifre
        || (vk >= 0x41 && vk <= 0x5A)     // lettere
        || (vk >= 0x60 && vk <= 0x6F)     // tastierino
        || (vk >= 0x70 && vk <= 0x87)     // F1–F24
        || (vk >= 0xA0 && vk <= 0xA5)     // modificatori destro/sinistro
        || (vk >= 0xBA && vk <= 0xC0)     // tasti di punteggiatura
        || (vk >= 0xDB && vk <= 0xDF);
    // fuori: tasto Windows, menu, sospensione, tasti multimediali/browser/avvio programmi, Stamp, Pausa…

    static bool Alt(IEnumerable<int> d) => d.Any(k => k is 0x12 or 0xA4 or 0xA5);
    static bool Ctrl(IEnumerable<int> d) => d.Any(k => k is 0x11 or 0xA2 or 0xA3);

    /// <summary>Scorciatoie bloccate anche se i singoli tasti sarebbero permessi (cambiare finestra, chiuderla, aprire Start o Gestione attività, revocare il controllo…).</summary>
    public static bool IsBlockedCombo(int vk, IEnumerable<int> held)
    {
        bool alt = Alt(held), ctrl = Ctrl(held);
        if (alt && vk is 0x09 or 0x1B or 0x73 or 0x20) return true;     // Alt+Tab, Alt+Esc, Alt+F4, Alt+Spazio
        if (ctrl && vk == 0x1B) return true;                             // Ctrl+Esc e Ctrl+Maiusc+Esc
        if (ctrl && alt && vk is 0x52 or 0x2E or 0x23) return true;     // Ctrl+Alt+R (revoca), Ctrl+Alt+Canc/Fine
        return false;
    }
}

/// <summary>Cosa sa fare il PC di chi condivide (mouse e tastiera). Sulla macchina vera è SendInput.</summary>
public interface IInputSink
{
    void MoveTo(int x, int y);
    void Button(int button, bool down);          // 0 sinistro, 1 destro, 2 centrale
    void Wheel(int delta, bool horizontal);
    void Key(int vk, bool down, bool extended);
    Point CursorPos { get; }
    /// <summary>Il punto appartiene (o appartiene a una finestra figlia/proprietaria) alla finestra condivisa.</summary>
    bool IsOverWindow(int x, int y, IntPtr hwnd);
    /// <summary>Appunti del PC (solo testo).</summary>
    string? GetClipboardText();
    bool SetClipboardText(string text);
    /// <summary>Cambia ogni volta che gli appunti cambiano.</summary>
    uint ClipboardSeq { get; }
}

/// <summary>
/// Controllo remoto: chi condivide lo schermo lo concede a UNA sola persona, e può riprenderselo in ogni momento.
/// Tutte le regole di sicurezza stanno qui: solo la persona scelta (identificata dal collegamento, non da ciò che scrive),
/// solo dentro l'area condivisa, tasti e scorciatoie pericolosi bloccati, limite di frequenza,
/// pausa quando chi condivide muove il mouse, rilascio di tutto alla revoca, nessuna eredità tra un collegamento e l'altro.
/// </summary>
public sealed class RemoteControl : IDisposable
{
    public const int PauseMs = 3000;
    const double MaxEventsPerSecond = 600, Burst = 200;

    readonly StreamHost _host;
    readonly IInputSink _sink;
    readonly Func<Rectangle> _area;
    IntPtr _window;
    /// <summary>Finestra condivisa (0 = un monitor intero): cambia se chi condivide cambia sorgente.</summary>
    public IntPtr Window { get => _window; set => _window = value; }
    readonly Func<uint, string?> _nameOf;
    readonly object _lock = new();
    readonly Dictionary<int, bool> _keys = new();     // tasti premuti da noi → estesi?
    readonly HashSet<int> _buttons = new();
    readonly System.Threading.Timer _timer;
    uint? _controller;
    long _pausedUntil, _lastInject;
    Point? _expected;
    Point _lastSeen;
    bool _pausedReported, _disposed;
    double _tokens = Burst;
    long _lastRefill = Environment.TickCount64;

    public int Blocked { get; private set; }

    /// <summary>Copia e incolla di testo tra i due PC (solo mentre c'è il controllo). Chi condivide può spegnerlo.</summary>
    public bool ShareClipboard { get; set; } = true;
    long _lastClipIn;

    /// <summary>Cambia chi ha il controllo o lo stato di pausa (può arrivare da un altro thread).</summary>
    public event Action? Changed;

    public RemoteControl(StreamHost host, IInputSink sink, Func<Rectangle> area, IntPtr window, Func<uint, string?> nameOf)
    {
        _host = host; _sink = sink; _area = area; _window = window; _nameOf = nameOf;
        _host.InputReceived += OnInput;
        _host.ClipReceived += OnClip;
        _host.SessionOpened += OnSessionOpened;
        _host.ViewersChanged += OnViewersChanged;
        _timer = new System.Threading.Timer(_ => Tick(), null, 50, 50);
    }

    public uint? Controller { get { lock (_lock) return _controller; } }
    public string? ControllerName { get { var c = Controller; return c == null ? null : _nameOf(c.Value) ?? L("Qualcuno"); } }
    public bool Paused => Environment.TickCount64 < _pausedUntil;

    /// <summary>Dà il controllo a una persona che sta guardando; l'eventuale controllo precedente termina.</summary>
    public bool Grant(uint key)
    {
        lock (_lock)
        {
            if (_disposed || !_host.Viewers().Any(v => v.Key == key)) return false;
            if (_controller != null) ReleaseAndNotify();
            _controller = key;
            _pausedUntil = 0; _pausedReported = false; _expected = null;
            _tokens = Burst;
            _host.SendControl(key, true);
        }
        Changed?.Invoke();
        return true;
    }

    public void Revoke()
    {
        lock (_lock)
        {
            if (_controller == null) return;
            ReleaseAndNotify();
            _controller = null;
            _pausedUntil = 0; _pausedReported = false;
        }
        Changed?.Invoke();
    }

    void ReleaseAndNotify()   // _lock preso
    {
        ReleaseAll();
        if (_controller is uint c) _host.SendControl(c, false);
    }

    void ReleaseAll()
    {
        foreach (var (vk, ext) in _keys.ToList()) { try { _sink.Key(vk, false, ext); } catch { } }
        _keys.Clear();
        foreach (var b in _buttons.ToList()) { try { _sink.Button(b, false); } catch { } }
        _buttons.Clear();
    }

    void OnSessionOpened(uint key)
    {
        bool revoke;
        lock (_lock) revoke = _controller == key;
        if (revoke) Revoke();   // un nuovo collegamento non eredita mai il controllo
    }

    void OnViewersChanged()
    {
        bool revoke;
        lock (_lock) revoke = _controller is uint c && !_host.Viewers().Any(v => v.Key == c);
        if (revoke) Revoke();
    }

    Point Map(ushort nx, ushort ny)
    {
        var r = _area();
        return new Point(r.X + (int)Math.Round(nx / 65535.0 * Math.Max(0, r.Width - 1)), r.Y + (int)Math.Round(ny / 65535.0 * Math.Max(0, r.Height - 1)));
    }

    void OnInput(uint key, byte[] data)
    {
        if (data.Length == 1 && data[0] == InputWire.TRelease)   // chi controlla termina da solo il controllo
        {
            bool mine;
            lock (_lock) mine = !_disposed && _controller == key;
            if (mine) Revoke();
            return;
        }
        lock (_lock)
        {
            if (_disposed || _controller != key) return;      // solo la persona scelta
            if (Paused) return;
            long now = Environment.TickCount64;
            _tokens = Math.Min(Burst, _tokens + (now - _lastRefill) / 1000.0 * MaxEventsPerSecond);
            _lastRefill = now;
            if (_tokens < 1) { Blocked++; return; }
            _tokens -= 1;
            if (!InputWire.TryParse(data, out var ev)) { Blocked++; return; }

            try
            {
                switch (ev.Type)
                {
                    case InputWire.TMove:
                        MoveTo(Map(ev.X, ev.Y));
                        break;
                    case InputWire.TButton:
                    {
                        var p = Map(ev.X, ev.Y);
                        if (ev.Down)
                        {
                            if (_window != IntPtr.Zero && !_sink.IsOverWindow(p.X, p.Y, _window)) { Blocked++; return; }   // un'altra finestra sta sopra
                            MoveTo(p);
                            _buttons.Add(ev.Button);
                            _sink.Button(ev.Button, true);
                        }
                        else if (_buttons.Remove(ev.Button))
                        {
                            MoveTo(p);
                            _sink.Button(ev.Button, false);
                        }
                        break;
                    }
                    case InputWire.TWheel:
                    {
                        var p = Map(ev.X, ev.Y);
                        if (_window != IntPtr.Zero && !_sink.IsOverWindow(p.X, p.Y, _window)) { Blocked++; return; }
                        MoveTo(p);
                        _sink.Wheel(Math.Clamp((int)ev.Delta, -1200, 1200), ev.Horizontal);
                        break;
                    }
                    case InputWire.TKey:
                        if (ev.Down)
                        {
                            if (!KeyPolicy.IsAllowedKey(ev.Vk) || KeyPolicy.IsBlockedCombo(ev.Vk, _keys.Keys)) { Blocked++; return; }
                            _keys[ev.Vk] = ev.Extended;
                            _sink.Key(ev.Vk, true, ev.Extended);
                            if ((ev.Vk == 0x43 || ev.Vk == 0x58) && ShareClipboard && (_keys.ContainsKey(0x11) || _keys.ContainsKey(0xA2) || _keys.ContainsKey(0xA3)))
                                SendClipLater(key);   // Ctrl+C / Ctrl+X: il testo copiato va a chi controlla
                        }
                        else if (_keys.Remove(ev.Vk, out var ext))
                            _sink.Key(ev.Vk, false, ext);
                        break;
                }
                _lastInject = now;
            }
            catch { }
        }
    }

    /// <summary>Il controllore manda il suo testo copiato: finisce negli appunti di questo PC (poi lui preme Ctrl+V).</summary>
    void OnClip(uint key, byte[] data)
    {
        lock (_lock)
        {
            if (_disposed || _controller != key || !ShareClipboard || Paused || data.Length == 0 || data.Length > 65536) return;
            long now = Environment.TickCount64;
            if (now - _lastClipIn < 200) return;
            _lastClipIn = now;
            try { _sink.SetClipboardText(System.Text.Encoding.UTF8.GetString(data)); } catch { }
        }
    }

    void SendClipLater(uint key)
    {
        uint seq;
        try { seq = _sink.ClipboardSeq; } catch { return; }
        _ = Task.Run(async () =>
        {
            foreach (int wait in new[] { 300, 400, 800 })
            {
                await Task.Delay(wait);
                try
                {
                    if (Controller != key || !ShareClipboard) return;
                    if (_sink.ClipboardSeq == seq) continue;      // l'app non ha ancora copiato
                    var text = _sink.GetClipboardText();
                    if (string.IsNullOrEmpty(text)) return;
                    var b = System.Text.Encoding.UTF8.GetBytes(text);
                    if (b.Length <= 65536) _host.SendClip(key, b);
                    return;
                }
                catch { return; }
            }
        });
    }

    void MoveTo(Point p)
    {
        _sink.MoveTo(p.X, p.Y);
        _expected = p;
        _lastInject = Environment.TickCount64;
    }

    /// <summary>Se chi condivide muove il mouse, il controllo si mette in pausa finché non smette.</summary>
    void Tick()
    {
        bool notify = false;
        lock (_lock)
        {
            if (_disposed || _controller == null) return;
            long now = Environment.TickCount64;
            Point cur;
            try { cur = _sink.CursorPos; } catch { return; }
            bool moved = Math.Abs(cur.X - _lastSeen.X) > 3 || Math.Abs(cur.Y - _lastSeen.Y) > 3;

            if (Paused)
            {
                if (moved) { _pausedUntil = now + PauseMs; _lastSeen = cur; }   // sta ancora usando il mouse: la pausa continua
            }
            else
            {
                if (_pausedReported) { _pausedReported = false; notify = true; _expected = null; }
                if (_expected is Point e && now - _lastInject > 60 && (Math.Abs(cur.X - e.X) > 8 || Math.Abs(cur.Y - e.Y) > 8))
                {
                    ReleaseAll();
                    _pausedUntil = now + PauseMs;
                    _pausedReported = true;
                    _expected = null;
                    notify = true;
                }
                _lastSeen = cur;
            }
        }
        if (notify) Changed?.Invoke();
    }

    public void Dispose()
    {
        lock (_lock) { if (_disposed) return; }
        Revoke();
        lock (_lock) _disposed = true;
        _host.InputReceived -= OnInput;
        _host.ClipReceived -= OnClip;
        _host.SessionOpened -= OnSessionOpened;
        _host.ViewersChanged -= OnViewersChanged;
        _timer.Dispose();
    }
}
