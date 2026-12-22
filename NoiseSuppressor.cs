// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
namespace Concilium;

/// <summary>
/// Soppressore di rumore a dominio di frequenza, tutto in C# (nessuna DLL nativa).
/// STFT 512 campioni / passo 256 (finestra sqrt-Hann), stima del rumore a minimo inseguito,
/// guadagno Wiener "decision-directed" per evitare il rumore musicale.
/// Lavora su campioni float normalizzati (-1..1) a 48 kHz mono. Latenza aggiunta: 512 campioni (~11 ms).
/// </summary>
public sealed class NoiseSuppressor
{
    const int N = 512;          // dimensione FFT
    const int H = 256;          // passo
    const int B = N / 2 + 1;    // bin utili

    float _bias = 2.0f;               // quanto rumore si presume (maggiore = più aggressivo)
    const float NoiseRise = 1.002f;   // quanto il minimo può salire a ogni passo (~1,6 dB/s)
    const float DdAlpha = 0.98f;      // peso del passato nella stima a priori dell'SNR
    float _minGain = 0.08f;           // attenuazione massima

    /// <summary>0 = bassa (~ -12 dB), 1 = media (~ -22 dB), 2 = alta (~ -30 dB)</summary>
    public int Strength
    {
        set
        {
            if (value <= 0) { _minGain = 0.25f; _bias = 1.2f; }        // bassa
            else if (value == 1) { _minGain = 0.08f; _bias = 2.0f; }   // media
            else { _minGain = 0.03f; _bias = 4.0f; }                   // alta
        }
    }

    readonly float[] _win = new float[N];
    readonly float[] _inFrame = new float[N];
    readonly float[] _inNew = new float[H];
    readonly float[] _ola = new float[N];
    readonly float[] _ready = new float[H];
    readonly float[] _re = new float[N];
    readonly float[] _im = new float[N];
    readonly float[] _ps = new float[B];
    readonly float[] _nz = new float[B];
    readonly float[] _g = new float[B];
    readonly float[] _gam = new float[B];
    readonly float[] _cos = new float[N / 2];
    readonly float[] _sin = new float[N / 2];
    readonly int[] _rev = new int[N];
    int _fill;
    bool _primed;

    public NoiseSuppressor()
    {
        for (int i = 0; i < N; i++)
            _win[i] = MathF.Sqrt(0.5f - 0.5f * MathF.Cos(2f * MathF.PI * i / N));
        for (int i = 0; i < N / 2; i++)
        {
            _cos[i] = MathF.Cos(2f * MathF.PI * i / N);
            _sin[i] = -MathF.Sin(2f * MathF.PI * i / N);
        }
        int bits = 9;
        for (int i = 0; i < N; i++)
        {
            int r = 0;
            for (int b = 0; b < bits; b++)
                if ((i & (1 << b)) != 0) r |= 1 << (bits - 1 - b);
            _rev[i] = r;
        }
        Array.Fill(_g, 1f);
    }

    /// <summary>Elabora i campioni sul posto.</summary>
    public void Process(float[] data, int count)
    {
        for (int i = 0; i < count; i++)
        {
            float x = data[i];
            data[i] = _ready[_fill];
            _inNew[_fill] = x;
            if (++_fill == H)
            {
                ProcessFrame();
                _fill = 0;
            }
        }
    }

    void ProcessFrame()
    {
        Array.Copy(_inFrame, H, _inFrame, 0, N - H);
        Array.Copy(_inNew, 0, _inFrame, N - H, H);

        for (int i = 0; i < N; i++)
        {
            _re[i] = _inFrame[i] * _win[i];
            _im[i] = 0f;
        }
        Fft();

        for (int k = 0; k < B; k++)
        {
            float p = _re[k] * _re[k] + _im[k] * _im[k] + 1e-12f;

            if (!_primed)
            {
                _ps[k] = p;
                _nz[k] = p;
            }
            else
            {
                _ps[k] = 0.5f * _ps[k] + 0.5f * p;
                _nz[k] = _ps[k] < _nz[k] ? _ps[k] : MathF.Min(_nz[k] * NoiseRise, _ps[k]);
            }

            float noise = MathF.Max(_nz[k] * _bias, 1e-12f);
            float gamma = p / noise;                                   // SNR a posteriori
            float xi = DdAlpha * _g[k] * _g[k] * _gam[k]               // SNR a priori (decision-directed)
                     + (1f - DdAlpha) * MathF.Max(gamma - 1f, 0f);
            float g = xi / (1f + xi);
            if (g < _minGain) g = _minGain;

            _gam[k] = gamma;
            _g[k] = g;
        }
        _primed = true;

        for (int k = 0; k < B; k++)
        {
            _re[k] *= _g[k];
            _im[k] *= _g[k];
        }
        for (int k = 1; k < N / 2; k++)
        {
            _re[N - k] = _re[k];
            _im[N - k] = -_im[k];
        }

        // FFT inversa: coniugo, FFT, coniugo, /N
        for (int i = 0; i < N; i++) _im[i] = -_im[i];
        Fft();
        float inv = 1f / N;
        for (int i = 0; i < N; i++)
            _ola[i] += _re[i] * inv * _win[i];

        Array.Copy(_ola, 0, _ready, 0, H);
        Array.Copy(_ola, H, _ola, 0, N - H);
        Array.Clear(_ola, N - H, H);
    }

    void Fft()
    {
        for (int i = 0; i < N; i++)
        {
            int j = _rev[i];
            if (j > i)
            {
                (_re[i], _re[j]) = (_re[j], _re[i]);
                (_im[i], _im[j]) = (_im[j], _im[i]);
            }
        }
        for (int size = 2; size <= N; size <<= 1)
        {
            int half = size >> 1, step = N / size;
            for (int start = 0; start < N; start += size)
            {
                for (int j = 0, t = 0; j < half; j++, t += step)
                {
                    int a = start + j, b = a + half;
                    float wr = _cos[t], wi = _sin[t];
                    float xr = _re[b] * wr - _im[b] * wi;
                    float xi = _re[b] * wi + _im[b] * wr;
                    _re[b] = _re[a] - xr;
                    _im[b] = _im[a] - xi;
                    _re[a] += xr;
                    _im[a] += xi;
                }
            }
        }
    }
}
