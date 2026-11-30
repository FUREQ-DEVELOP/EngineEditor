using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Aeris.Engine;

namespace Aeris.Editor;

internal sealed class AtmeraViewport : HwndHost
{
    private const int ChildStyle = 0x56000000;
    private nint window;
    private RenderSession? session;
    private Scene scene = new();
    private string backend = "D3D11";
    private double focusX, focusY, focusZ;
    public string DeviceInfo => session?.DeviceInfo ?? "ATMERA";
    public event Action<string>? Failed;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowExW(int exStyle, string className, string windowName,
        int style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint handle);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MoveWindow(nint handle, int x, int y, int width, int height,
        [MarshalAs(UnmanagedType.Bool)] bool repaint);

    protected override HandleRef BuildWindowCore(HandleRef parent)
    {
        window = CreateWindowExW(0, "static", "Aeris Scene", ChildStyle, 0, 0,
            WidthPixels, HeightPixels, parent.Handle, 0, 0, 0);
        if (window == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
        StartSession();
        SizeChanged += OnSizeChanged;
        CompositionTarget.Rendering += OnRendering;
        return new HandleRef(this, window);
    }

    protected override void DestroyWindowCore(HandleRef handle)
    {
        CompositionTarget.Rendering -= OnRendering;
        SizeChanged -= OnSizeChanged;
        session?.Dispose();
        session = null;
        if (window != 0) DestroyWindow(window);
        window = 0;
    }

    public void SetScene(Scene value)
    {
        scene = value;
        if (window != 0) StartSession();
    }

    public void FocusOn(SceneObject value)
    {
        focusX = value.X; focusY = value.Y; focusZ = value.Z;
        if (window != 0) StartSession();
    }

    public void SetBackend(string value)
    {
        if (value is not ("D3D11" or "D3D12")) throw new ArgumentOutOfRangeException(nameof(value));
        if (backend == value) return;
        backend = value;
        if (window != 0) StartSession();
    }

    private int WidthPixels => Math.Max(1, (int)Math.Round(ActualWidth));
    private int HeightPixels => Math.Max(1, (int)Math.Round(ActualHeight));

    private void StartSession()
    {
        session?.Dispose();
        session = null;
        try
        {
            var dll = Path.Combine(AppContext.BaseDirectory, $"ATMERA.{backend}.dll");
            session = new RenderSession(dll, window, (uint)WidthPixels, (uint)HeightPixels,
                CubeShader.Build(scene, focusX, focusY, focusZ));
        }
        catch (Exception error) { Failed?.Invoke(error.Message); }
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (window == 0) return;
        MoveWindow(window, 0, 0, WidthPixels, HeightPixels, true);
        try { session?.Resize((uint)WidthPixels, (uint)HeightPixels); }
        catch (Exception error) { Failed?.Invoke(error.Message); }
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (!IsVisible || session is null) return;
        try { session.Render(); }
        catch (Exception error)
        {
            CompositionTarget.Rendering -= OnRendering;
            Failed?.Invoke(error.Message);
        }
    }
}

internal sealed class RenderSession : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct RenderDesc
    {
        public uint Size;
        public nint Window;
        public uint Width;
        public uint Height;
        public uint Warp;
        public nint Source;
        public uint SourceSize;
        public uint CapturePixel;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Api
    {
        public uint Size;
        public uint Version;
        public nint BackendId;
        public nint Create;
        public nint GetCaps;
        public nint Resize;
        public nint Render;
        public nint GetPixel;
        public nint Destroy;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Caps
    {
        public uint Size;
        public uint Major;
        public uint FeatureLevel;
        public uint ShaderModel;
        public uint Software;
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint GetApi(uint version, out nint pointer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint Create(ref RenderDesc desc, out nint handle);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint GetCaps(nint handle, ref Caps caps);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint ResizeFn(nint handle, uint width, uint height);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint RenderFn(nint handle);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Destroy(nint handle);

    private nint library;
    private nint renderer;
    private readonly ResizeFn resize;
    private readonly RenderFn render;
    private readonly Destroy destroy;
    public string DeviceInfo { get; }

    public RenderSession(string dll, nint window, uint width, uint height, string shader)
    {
        library = NativeLibrary.Load(dll);
        try
        {
            var getApi = Marshal.GetDelegateForFunctionPointer<GetApi>(
                NativeLibrary.GetExport(library, "atmera_get_render_api"));
            if (getApi(1, out var pointer) != 0 || pointer == 0)
                throw new InvalidOperationException("ATMERA rendering ABI is unavailable.");
            var api = Marshal.PtrToStructure<Api>(pointer);
            if (api.Size < Marshal.SizeOf<Api>() || api.Version != 1 || api.Create == 0 ||
                api.GetCaps == 0 || api.Resize == 0 || api.Render == 0 || api.Destroy == 0)
                throw new InvalidOperationException("ATMERA rendering API is incomplete.");
            var create = Marshal.GetDelegateForFunctionPointer<Create>(api.Create);
            resize = Marshal.GetDelegateForFunctionPointer<ResizeFn>(api.Resize);
            render = Marshal.GetDelegateForFunctionPointer<RenderFn>(api.Render);
            destroy = Marshal.GetDelegateForFunctionPointer<Destroy>(api.Destroy);
            var bytes = Encoding.UTF8.GetBytes(shader);
            var source = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, source, bytes.Length);
                var desc = new RenderDesc { Size = (uint)Marshal.SizeOf<RenderDesc>(), Window = window,
                    Width = width, Height = height, Source = source, SourceSize = (uint)bytes.Length };
                var status = create(ref desc, out renderer);
                if (status != 0)
                {
                    desc.Warp = 1;
                    status = create(ref desc, out renderer);
                }
                if (status != 0 || renderer == 0)
                    throw new InvalidOperationException($"ATMERA renderer creation failed: 0x{status:X8}.");
            }
            finally { Marshal.FreeHGlobal(source); }
            var caps = new Caps { Size = (uint)Marshal.SizeOf<Caps>() };
            if (Marshal.GetDelegateForFunctionPointer<GetCaps>(api.GetCaps)(renderer, ref caps) != 0)
                throw new InvalidOperationException("ATMERA capability query failed.");
            DeviceInfo = $"ATMERA D3D{caps.Major}" + (caps.Software != 0 ? " · WARP" : " · GPU");
        }
        catch { Dispose(); throw; }
    }

    public void Resize(uint width, uint height)
    {
        if (resize(renderer, width, height) != 0) throw new InvalidOperationException("ATMERA resize failed.");
    }
    public void Render()
    {
        if (render(renderer) != 0) throw new InvalidOperationException("ATMERA render failed.");
    }
    public void Dispose()
    {
        if (renderer != 0) { destroy(renderer); renderer = 0; }
        if (library != 0) { NativeLibrary.Free(library); library = 0; }
    }
}

internal static class CubeShader
{
    public static string Build(Scene scene, double focusX = 0, double focusY = 0, double focusZ = 0)
    {
        static string N(double value) => value.ToString("0.0######", CultureInfo.InvariantCulture);
        var boxes = new StringBuilder();
        foreach (var obj in scene.Objects.Take(32))
        {
            if (obj.Primitive != PrimitiveKind.Cube) continue;
            boxes.Append("hitBox(origin, direction, float3(").Append(N(obj.X)).Append(",")
                .Append(N(obj.Y)).Append(",").Append(N(obj.Z)).Append("), nearest, face);\n");
        }
        return ("""
            struct VOut { float4 position : SV_Position; float2 uv : TEXCOORD0; };
            VOut VSMain(uint id : SV_VertexID) {
                float2 p[3] = { float2(-1,-1), float2(-1,3), float2(3,-1) };
                VOut v; v.position = float4(p[id],0,1); v.uv = p[id] * float2(0.5,-0.5) + 0.5;
                return v;
            }
            void hitBox(float3 origin, float3 direction, float3 center,
                        inout float nearest, inout float3 face) {
                float3 low = (center - 0.5 - origin) / direction;
                float3 high = (center + 0.5 - origin) / direction;
                float3 a = min(low, high), b = max(low, high);
                float enter = max(max(a.x,a.y),a.z), leave = min(min(b.x,b.y),b.z);
                if (enter <= 0 || enter >= leave || enter >= nearest) return;
                nearest = enter;
                float3 local = origin + enter * direction - center;
                float3 delta = abs(abs(local) - 0.5);
                face = delta.x < delta.y && delta.x < delta.z ? float3(sign(local.x),0,0)
                    : delta.y < delta.z ? float3(0,sign(local.y),0) : float3(0,0,sign(local.z));
            }
            float4 PSMain(VOut input) : SV_Target {
                float3 target = FOCUS;
                float3 camera = target + float3(3,2.4,-4);
                float3 direction = normalize(target-camera);
                float3 right = normalize(cross(float3(0,1,0),direction));
                float3 up = cross(direction,right);
                float3 origin = camera + (input.uv.x-0.5)*right*4 + (0.5-input.uv.y)*up*4;
                float nearest = 1e9; float3 face = 0;
            """ + boxes + """
                if (nearest == 1e9) return float4(0.10,0.12,0.15,1);
                float light = 0.50 + 0.35 * saturate(dot(face,normalize(float3(0.5,0.9,-0.6))));
                return float4(float3(0.33,0.68,0.89)*light,1);
            }
            """).Replace("FOCUS", $"float3({N(focusX)},{N(focusY)},{N(focusZ)})");
    }
}

