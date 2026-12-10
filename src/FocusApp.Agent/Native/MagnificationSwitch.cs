using System.Runtime.InteropServices;
using FocusApp.Core.Grayscale;
using FocusApp.Core.Policy;

namespace FocusApp.Agent.Native;

internal sealed class MagnificationSwitch : IGrayscaleSwitch
{
    // Microsoft's fullscreen magnifier sample. The matrix is applied inside the desktop compositor.
    private static readonly float[] Gray =
    [
        0.3f, 0.3f, 0.3f, 0f, 0f,
        0.6f, 0.6f, 0.6f, 0f, 0f,
        0.1f, 0.1f, 0.1f, 0f, 0f,
        0f, 0f, 0f, 1f, 0f,
        0f, 0f, 0f, 0f, 1f,
    ];

    private static readonly float[] Identity =
    [
        1f, 0f, 0f, 0f, 0f,
        0f, 1f, 0f, 0f, 0f,
        0f, 0f, 1f, 0f, 0f,
        0f, 0f, 0f, 1f, 0f,
        0f, 0f, 0f, 0f, 1f,
    ];

    private bool _ready;
    private bool _transformEngaged;

    public GrayscaleBackendKind Kind => GrayscaleBackendKind.Magnification;

    public GrayscaleApplyResult Apply(bool grayscale)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            if (!Ensure())
            {
                watch.Stop();
                return new GrayscaleApplyResult(false, watch.Elapsed, "Magnification could not start (error " + Marshal.GetLastWin32Error() + ").");
            }

            if (TrySet(grayscale) || EngageTransformAndSet(grayscale))
            {
                watch.Stop();
                return new GrayscaleApplyResult(true, watch.Elapsed, null);
            }

            watch.Stop();
            return new GrayscaleApplyResult(false, watch.Elapsed, "Magnification colour effect failed (error " + Marshal.GetLastWin32Error() + ").");
        }
        catch (Exception ex)
        {
            watch.Stop();
            return new GrayscaleApplyResult(false, watch.Elapsed, ex.Message);
        }
    }

    public bool TryReadIsGrayscale(out bool grayscale)
    {
        grayscale = false;
        if (!_ready)
        {
            return false;
        }

        var effect = default(NativeMethods.MagColorEffect);
        if (!NativeMethods.MagGetFullscreenColorEffect(ref effect))
        {
            return false;
        }

        grayscale = Near(effect.M00, 0.3f) && Near(effect.M01, 0.3f) && Near(effect.M02, 0.3f)
            && Near(effect.M10, 0.6f) && Near(effect.M11, 0.6f) && Near(effect.M12, 0.6f)
            && Near(effect.M20, 0.1f) && Near(effect.M21, 0.1f) && Near(effect.M22, 0.1f);
        return true;
    }

    public void Release()
    {
        if (!_ready)
        {
            return;
        }

        var identity = Matrix(Identity);
        _ = NativeMethods.MagSetFullscreenColorEffect(ref identity);
        _ = NativeMethods.MagUninitialize();
        _ready = false;
        _transformEngaged = false;
    }

    private bool Ensure()
    {
        if (_ready)
        {
            return true;
        }

        if (!NativeMethods.MagInitialize())
        {
            return false;
        }

        _ = NativeMethods.MagShowSystemCursor(true);
        _ready = true;
        return true;
    }

    private bool TrySet(bool grayscale)
    {
        var effect = Matrix(grayscale ? Gray : Identity);
        return NativeMethods.MagSetFullscreenColorEffect(ref effect);
    }

    private bool EngageTransformAndSet(bool grayscale)
    {
        // Some Windows 11 builds ignore the colour matrix until the fullscreen magnifier is on.
        // 1× is not a zoom. The normal cursor is kept.
        if (_transformEngaged || !NativeMethods.MagSetFullscreenTransform(1f, 0, 0))
        {
            return false;
        }

        _transformEngaged = true;
        _ = NativeMethods.MagShowSystemCursor(true);
        return TrySet(grayscale);
    }

    private static NativeMethods.MagColorEffect Matrix(float[] values) => new()
    {
        M00 = values[0],
        M01 = values[1],
        M02 = values[2],
        M03 = values[3],
        M04 = values[4],
        M10 = values[5],
        M11 = values[6],
        M12 = values[7],
        M13 = values[8],
        M14 = values[9],
        M20 = values[10],
        M21 = values[11],
        M22 = values[12],
        M23 = values[13],
        M24 = values[14],
        M30 = values[15],
        M31 = values[16],
        M32 = values[17],
        M33 = values[18],
        M34 = values[19],
        M40 = values[20],
        M41 = values[21],
        M42 = values[22],
        M43 = values[23],
        M44 = values[24],
    };

    private static bool Near(float actual, float expected) => Math.Abs(actual - expected) < 0.05f;
}
