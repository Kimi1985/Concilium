// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Runtime.InteropServices;

namespace Concilium;

/// <summary>
/// Cattura di un monitor con Desktop Duplication (DXGI): veloce, usa la scheda video, dice da sola quando nulla è cambiato.
/// Le interfacce COM sono chiamate direttamente dalla tabella dei metodi (indici verificati con le intestazioni di Windows).
/// </summary>
public sealed unsafe class DxgiGrabber : IFrameSource
{
    [DllImport("d3d11.dll", ExactSpelling = true)]
    static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, uint flags, IntPtr levels, uint nLevels,
        uint sdkVersion, out IntPtr device, out int level, out IntPtr context);
    [DllImport("dxgi.dll", ExactSpelling = true)]
    static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr factory);

    static Guid IID_Factory1 = new("770aae78-f26f-4dba-a829-253c83d1b387");
    static Guid IID_Output1 = new("00cddea8-939b-4b83-a340-a685226666cc");
    static Guid IID_Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

    const int WaitTimeout = unchecked((int)0x887A0027);

    static IntPtr Vt(IntPtr o, int slot) => ((IntPtr*)*(IntPtr*)o)[slot];
    static void Rel(ref IntPtr p) { if (p != IntPtr.Zero) { Marshal.Release(p); p = IntPtr.Zero; } }

    readonly Rectangle _src;
    readonly DibSurface _dib;
    IntPtr _device, _ctx, _output1, _dup, _staging;
    bool _gotFirst;
    bool _disposed;

    public int Width => _dib.Width;
    public int Height => _dib.Height;
    public IntPtr Bits => _dib.Bits;
    public int Stride => _dib.Stride;
    public bool ShowCursor { get; set; } = true;
    public bool KnowsChanges => true;

    public DxgiGrabber(Rectangle source, int outW, int outH)
    {
        _src = source;
        _dib = new DibSurface(outW, outH);
        try { Init(); }
        catch { Dispose(); throw; }
    }

    static void Check(int hr, string what) { if (hr < 0) throw new Mf.MfException("DXGI: " + what, hr); }

    void Init()
    {
        IntPtr factory = IntPtr.Zero, adapter = IntPtr.Zero, output = IntPtr.Zero;
        try
        {
            Check(CreateDXGIFactory1(ref IID_Factory1, out factory), "CreateDXGIFactory1");
            bool found = false;
            byte* desc = stackalloc byte[96];   // fuori dai cicli (evita l'overflow dello stack)
            for (uint i = 0; !found; i++)
            {
                IntPtr ad;
                int hr = ((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)Vt(factory, 12))(factory, i, &ad);   // EnumAdapters1
                if (hr < 0) break;
                for (uint j = 0; ; j++)
                {
                    IntPtr op;
                    hr = ((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)Vt(ad, 7))(ad, j, &op);                // EnumOutputs
                    if (hr < 0) break;
                    hr = ((delegate* unmanaged<IntPtr, byte*, int>)Vt(op, 7))(op, desc);                          // GetDesc
                    int* r = (int*)(desc + 64);   // DesktopCoordinates
                    if (hr >= 0 && r[0] == _src.Left && r[1] == _src.Top && r[2] == _src.Right && r[3] == _src.Bottom)
                    {
                        adapter = ad; output = op; found = true;
                        break;
                    }
                    Marshal.Release(op);
                }
                if (!found) Marshal.Release(ad);
            }
            if (!found) throw new Mf.MfException(L("Cattura schermo: monitor non trovato"));

            Check(D3D11CreateDevice(adapter, 0 /*UNKNOWN*/, IntPtr.Zero, 0x20 /*BGRA*/, IntPtr.Zero, 0, 7, out _device, out _, out _ctx), "D3D11CreateDevice");
            Check(Marshal.QueryInterface(output, ref IID_Output1, out _output1), "IDXGIOutput1");

            // texture di appoggio leggibile dalla CPU
            uint* td = stackalloc uint[11];
            td[0] = (uint)_src.Width; td[1] = (uint)_src.Height; td[2] = 1; td[3] = 1;
            td[4] = 87;      // DXGI_FORMAT_B8G8R8A8_UNORM
            td[5] = 1; td[6] = 0;
            td[7] = 3;       // D3D11_USAGE_STAGING
            td[8] = 0;
            td[9] = 0x20000; // D3D11_CPU_ACCESS_READ
            td[10] = 0;
            IntPtr tex;
            Check(((delegate* unmanaged<IntPtr, uint*, IntPtr, IntPtr*, int>)Vt(_device, 5))(_device, td, IntPtr.Zero, &tex), "CreateTexture2D");
            _staging = tex;

            CreateDuplication();
        }
        finally
        {
            Rel(ref output); Rel(ref adapter); Rel(ref factory);
        }
    }

    void CreateDuplication()
    {
        IntPtr dup;
        int hr = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr*, int>)Vt(_output1, 22))(_output1, _device, &dup);   // DuplicateOutput
        Check(hr, "DuplicateOutput");
        _dup = dup;
    }

    public GrabResult Grab(int timeoutMs)
    {
        if (_dup == IntPtr.Zero)
        {
            try { CreateDuplication(); } catch { return GrabResult.Failed; }
        }

        byte* info = stackalloc byte[64];
        IntPtr res;
        int hr = ((delegate* unmanaged<IntPtr, uint, byte*, IntPtr*, int>)Vt(_dup, 8))(_dup, (uint)(_gotFirst ? timeoutMs : Math.Max(timeoutMs, 250)), info, &res);   // AcquireNextFrame
        if (hr == WaitTimeout) return GrabResult.NoChange;
        if (hr < 0)
        {
            Rel(ref _dup);   // accesso perso (cambio risoluzione, blocco schermo, UAC...): si ricrea al prossimo giro
            return GrabResult.Failed;
        }

        try
        {
            bool pointerOnly = *(long*)info == 0;   // LastPresentTime == 0: si è mosso solo il mouse
            if (_gotFirst && pointerOnly && !ShowCursor) return GrabResult.NoChange;
            if (res == IntPtr.Zero) return GrabResult.NoChange;

            IntPtr tex;
            if (Marshal.QueryInterface(res, ref IID_Texture2D, out tex) < 0) return GrabResult.Failed;
            try
            {
                ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)Vt(_ctx, 47))(_ctx, _staging, tex);   // CopyResource
                byte* mapped = stackalloc byte[16];
                hr = ((delegate* unmanaged<IntPtr, IntPtr, uint, int, uint, byte*, int>)Vt(_ctx, 14))(_ctx, _staging, 0, 1 /*READ*/, 0, mapped);   // Map
                if (hr < 0) return GrabResult.Failed;
                try
                {
                    byte* data = *(byte**)mapped;
                    int pitch = *(int*)(mapped + 8);
                    Scaler.Scale(data, pitch, _src.Width, _src.Height, (byte*)_dib.Bits, _dib.Stride, _dib.Width, _dib.Height);
                }
                finally { ((delegate* unmanaged<IntPtr, IntPtr, uint, void>)Vt(_ctx, 15))(_ctx, _staging, 0); }   // Unmap
            }
            finally { Marshal.Release(tex); }

            if (ShowCursor) CursorPainter.Draw(_dib.Dc, _src, 0, 0, _dib.Width, _dib.Height);
            _gotFirst = true;
            return GrabResult.Frame;
        }
        finally
        {
            Marshal.Release(res);
            ((delegate* unmanaged<IntPtr, int>)Vt(_dup, 14))(_dup);   // ReleaseFrame
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Rel(ref _dup); Rel(ref _staging); Rel(ref _output1); Rel(ref _ctx); Rel(ref _device);
        _dib.Dispose();
    }
}
