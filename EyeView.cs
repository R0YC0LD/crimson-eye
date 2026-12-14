using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CrimsonEye {
// Gözü üç geçişte çizer: sahne, karakter seçimi, tam çözünürlükte karakterler.
// Ekran kartı aygıtı kaybolursa (sürücü güncellemesi, sıfırlama) kendini yeniden kurar.
public class EyeView : Control {
    const uint SingleThreaded = 0x1, NoDriverThreads = 0x8;
    const int ValueCount = 80, NoiseSide = 256;
    const uint R8G8B8A8 = 28, B8G8R8A8 = 87, R16G16B16A16Float = 10;

    readonly EyeState state;
    readonly float[] values = new float[ValueCount];
    readonly IntPtr[] slot = new IntPtr[1];
    IntPtr device, context, chain, target, vertex, scenePixel, cellPixel, pixel, constant, atlas, atlasView, sampler, wrapSampler;
    IntPtr sceneTexture, sceneTarget, sceneView, cellTexture, cellTarget, cellView, noise, noiseView, match, matchView, trackTexture, trackView, oldTrackTexture, oldTrackView;
    IntPtr queryDisjoint, queryStart, queryEnd, queryMemory, valueMemory;
    long trackRevision = -1, nextQuery, retryAt;
    float trackChangedAt;
    int renderWidth, renderHeight, cellWidth, cellHeight, gridWidth, gridHeight, failures;
    bool ready, queryPending;

    D3D.UpdateSubresource update; D3D.SetShader setVS, setPS; D3D.SetSlots setConstants, setTextures, setSamplers;
    D3D.SetTargets setTargets; D3D.SetViewports setViewports; D3D.SetTopology setTopology; D3D.Draw draw;
    D3D.Present present; D3D.BeginEnd beginQuery, endQuery; D3D.GetData getQuery;

    public bool HoldsDevice { get { return ready; } }
    public string GpuName { get; private set; }
    public long Frames { get; private set; }
    public double GpuMilliseconds { get; private set; }

    public EyeView(EyeState state) {
        this.state = state;
        GpuName = "";
        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = Color.Black;
    }

    protected override void OnPaint(PaintEventArgs e) { Render(); }
    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnHandleDestroyed(EventArgs e) {
        ReleaseDevice();
        base.OnHandleDestroyed(e);
    }

    public void Render() {
        if (!IsHandleCreated || IsDisposed || Width < 1 || Height < 1) return;
        if (!ready && Stopwatch.GetTimestamp() < retryAt) return;
        try {
            if (!ready) CreateDevice();
            DrawFrame();
            D3D.Check(present(chain, 0, 0), "Present");
            Frames++;
            if (failures > 0) { Program.Log("Çizim yeniden kuruldu"); failures = 0; }
        } catch (D3DException e) {
            ReleaseDevice();
            failures++;
            retryAt = Stopwatch.GetTimestamp() + Stopwatch.Frequency * Math.Min(30, failures);
            Program.Log("Çizim hatası: " + e.Message);
        }
    }

    void CreateDevice() {
        var desc = new D3D.SwapDesc { Width = (uint)Width, Height = (uint)Height, RefreshDenominator = 1, Format = R8G8B8A8, SampleCount = 1, BufferUsage = 0x20, BufferCount = 2, Window = Handle, Windowed = 1, SwapEffect = 4 };
        uint level;
        D3D.Check(D3D.D3D11CreateDeviceAndSwapChain(IntPtr.Zero, 1, IntPtr.Zero, SingleThreaded | NoDriverThreads, IntPtr.Zero, 0, 7, ref desc, out chain, out device, out level, out context), "Direct3D aygıtı");
        ReadAdapter();
        LoadShader("eye-vs.cso", 12, out vertex);
        LoadShader("eye-ps.cso", 15, out pixel);
        LoadShader("eye-scene.cso", 15, out scenePixel);
        LoadShader("eye-cells.cso", 15, out cellPixel);
        var buffer = new D3D.BufferDesc { ByteWidth = ValueCount * 4, BindFlags = 4 };
        D3D.Check(D3D.Method<D3D.CreateBuffer>(device, 3)(device, ref buffer, IntPtr.Zero, out constant), "Sabitler");
        valueMemory = Marshal.AllocHGlobal(ValueCount * 4);
        var random = new byte[NoiseSide * NoiseSide * 4];
        new Random(1907).NextBytes(random);
        CreateTexture(random, NoiseSide, NoiseSide, out noise, out noiseView);
        CreateTexture(GlyphSet.Table, GlyphSet.TableSide, GlyphSet.TableSide, out match, out matchView);
        sampler = CreateSampler(3);
        wrapSampler = CreateSampler(1);
        update = D3D.Method<D3D.UpdateSubresource>(context, 48);
        setVS = D3D.Method<D3D.SetShader>(context, 11);
        setPS = D3D.Method<D3D.SetShader>(context, 9);
        setConstants = D3D.Method<D3D.SetSlots>(context, 16);
        setTextures = D3D.Method<D3D.SetSlots>(context, 8);
        setSamplers = D3D.Method<D3D.SetSlots>(context, 10);
        setTargets = D3D.Method<D3D.SetTargets>(context, 33);
        setViewports = D3D.Method<D3D.SetViewports>(context, 44);
        setTopology = D3D.Method<D3D.SetTopology>(context, 24);
        draw = D3D.Method<D3D.Draw>(context, 13);
        present = D3D.Method<D3D.Present>(chain, 8);
        ResizeTarget();
        SetupQueries();
        ready = true;
    }

    void ReadAdapter() {
        IntPtr dxgi = IntPtr.Zero, adapter = IntPtr.Zero;
        try {
            var iid = new Guid("54EC77FA-1377-44E6-8C32-88FD5F44C84C");
            D3D.Check(Marshal.QueryInterface(device, ref iid, out dxgi), "DXGI aygıtı");
            D3D.Check(D3D.Method<D3D.GetAdapter>(dxgi, 7)(dxgi, out adapter), "Ekran kartı");
            D3D.AdapterDesc desc;
            D3D.Check(D3D.Method<D3D.GetAdapterDesc>(adapter, 8)(adapter, out desc), "Ekran kartı bilgisi");
            GpuName = desc.Description;
        } finally { D3D.Release(ref adapter); D3D.Release(ref dxgi); }
    }

    void LoadShader(string name, int method, out IntPtr shader) {
        using (Stream stream = typeof(EyeView).Assembly.GetManifestResourceStream(name))
        using (var reader = new BinaryReader(stream)) {
            byte[] bytes = reader.ReadBytes((int)stream.Length);
            GCHandle pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try { D3D.Check(D3D.Method<D3D.CreateShader>(device, method)(device, pin.AddrOfPinnedObject(), (UIntPtr)bytes.Length, IntPtr.Zero, out shader), name); }
            finally { pin.Free(); }
        }
    }

    IntPtr CreateSampler(uint address) {
        var desc = new D3D.SamplerDesc { Filter = 0x15, AddressU = address, AddressV = address, AddressW = address, MaxAnisotropy = 1, ComparisonFunc = 1, MaxLOD = float.MaxValue };
        IntPtr created;
        D3D.Check(D3D.Method<D3D.CreateSampler>(device, 23)(device, ref desc, out created), "Örnekleyici");
        return created;
    }

    void CreateTexture(byte[] pixels, int width, int height, out IntPtr texture, out IntPtr view) {
        var desc = new D3D.TextureDesc { Width = (uint)width, Height = (uint)height, MipLevels = 1, ArraySize = 1, Format = B8G8R8A8, SampleCount = 1, BindFlags = 8 };
        GCHandle pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        var data = new D3D.SubresourceData { Data = pin.AddrOfPinnedObject(), Pitch = (uint)(width * 4) };
        IntPtr initial = Marshal.AllocHGlobal(Marshal.SizeOf(data));
        try {
            Marshal.StructureToPtr(data, initial, false);
            D3D.Check(D3D.Method<D3D.CreateTexture>(device, 5)(device, ref desc, initial, out texture), "Doku");
        } finally { Marshal.FreeHGlobal(initial); pin.Free(); }
        D3D.Check(D3D.Method<D3D.CreateView>(device, 7)(device, texture, IntPtr.Zero, out view), "Doku görünümü");
    }

    void ResizeTarget() {
        if (target != IntPtr.Zero) {
            setTargets(context, 0, null, IntPtr.Zero);
            D3D.Release(ref target);
            D3D.Check(D3D.Method<D3D.ResizeBuffers>(chain, 13)(chain, 2, (uint)Width, (uint)Height, 0, 0), "Boyutlandırma");
        }
        Guid iid = D3D.TextureIID;
        IntPtr texture;
        D3D.Check(D3D.Method<D3D.GetBuffer>(chain, 9)(chain, 0, ref iid, out texture), "Arka tampon");
        try { D3D.Check(D3D.Method<D3D.CreateView>(device, 9)(device, texture, IntPtr.Zero, out target), "Çizim hedefi"); } finally { D3D.Release(ref texture); }
        renderWidth = Width;
        renderHeight = Height;
    }

    void CreateGrid(int width, int height, out IntPtr texture, out IntPtr to, out IntPtr view) {
        var desc = new D3D.TextureDesc { Width = (uint)width, Height = (uint)height, MipLevels = 1, ArraySize = 1, Format = R16G16B16A16Float, SampleCount = 1, BindFlags = 0x28 };
        D3D.Check(D3D.Method<D3D.CreateTexture>(device, 5)(device, ref desc, IntPtr.Zero, out texture), "Hücre ızgarası");
        D3D.Check(D3D.Method<D3D.CreateView>(device, 9)(device, texture, IntPtr.Zero, out to), "Hücre hedefi");
        D3D.Check(D3D.Method<D3D.CreateView>(device, 7)(device, texture, IntPtr.Zero, out view), "Hücre görünümü");
    }

    void ReleaseGrid() {
        D3D.Release(ref sceneTarget); D3D.Release(ref sceneView); D3D.Release(ref sceneTexture);
        D3D.Release(ref cellTarget); D3D.Release(ref cellView); D3D.Release(ref cellTexture);
        D3D.Release(ref atlasView); D3D.Release(ref atlas);
    }

    // Hücreler tam piksele oturur; karakterler bu boyutta yeniden çizildiği için keskin kalır.
    void EnsureCells() {
        int high = Math.Max(7, (int)Math.Round((4.5f + .075f * state.S.Density) * Math.Max(.75f, Height / 1080f))), wide = (int)Math.Round(high * .55f);
        int w = (Width + wide - 1) / wide, h = (Height + high - 1) / high;
        if (w == gridWidth && h == gridHeight && wide == cellWidth && high == cellHeight) return;
        for (uint i = 0; i < 2; i++) BindTexture(i, IntPtr.Zero);
        setTargets(context, 0, null, IntPtr.Zero);
        ReleaseGrid();
        CreateGrid(w * 2, h * 3, out sceneTexture, out sceneTarget, out sceneView);
        CreateGrid(w, h, out cellTexture, out cellTarget, out cellView);
        CreateTexture(GlyphSet.Pixels(wide, high), wide * GlyphSet.Count, high, out atlas, out atlasView);
        cellWidth = wide; cellHeight = high;
        gridWidth = w; gridHeight = h;
    }

    void UpdateTrack() {
        MediaTrack track = state.Track;
        if (track == null || track.Revision == trackRevision || state.MediaOpacity < .001f) return;
        D3D.Release(ref oldTrackView); D3D.Release(ref oldTrackTexture);
        oldTrackTexture = trackTexture; oldTrackView = trackView;
        trackTexture = trackView = IntPtr.Zero;
        CreateTexture(MediaArtwork.Pixels(track), MediaArtwork.Size, MediaArtwork.Size, out trackTexture, out trackView);
        trackRevision = track.Revision;
        trackChangedAt = state.Time;
    }

    // Sıra eye.hlsl içindeki U[] tanımlarıyla aynıdır.
    void FillValues() {
        Settings s = state.S;
        float[] v = values;
        MediaTrack track = state.Track;
        v[0] = Width; v[1] = Height; v[2] = state.X; v[3] = state.Y;
        v[4] = state.Time; v[5] = state.Stage; v[6] = s.Scale / 100f; v[7] = state.Morph;
        v[8] = state.Squint; v[9] = state.Closed; v[10] = state.Storm; v[11] = state.Wave;
        v[12] = s.Tears ? 1 : 0; v[13] = s.Scar ? 1 : 0; v[14] = s.Noise ? 1 : 0; v[15] = state.BeatWave;
        v[16] = state.Color[0]; v[17] = state.Color[1]; v[18] = state.Color[2]; v[19] = state.Openness;
        v[20] = state.AudioLevel; v[21] = state.AudioBass; v[22] = state.AudioMid; v[23] = state.AudioHigh;
        v[24] = state.AudioBeat; v[25] = state.MusicPhase; v[26] = state.MusicAmount; v[27] = state.Pupil;
        v[28] = state.MediaOpacity;
        v[29] = oldTrackView == IntPtr.Zero ? 1 : Math.Max(0, Math.Min(1, (state.Time - trackChangedAt) / .45f));
        v[30] = track == null || !s.SongProgress ? -1 : track.Progress;
        v[31] = state.Slit;
        v[32] = cellWidth; v[33] = cellHeight; v[34] = gridWidth; v[35] = gridHeight;
        v[36] = state.Breath; v[37] = state.Tear; v[38] = state.ViewX; v[39] = state.ViewY;
        DateTime now = state.Now();
        // Saniye kolu her saniye başında kısa bir adım atar.
        double step = Math.Min(1, now.Millisecond / 130.0), second = now.Second - 1 + step * step * (3 - 2 * step), minute = now.Minute + now.Second / 60.0;
        v[64] = state.Tired; v[65] = state.Fade; v[66] = state.LightX; v[67] = state.LightY;
        v[68] = (float)((now.Hour % 12 + minute / 60) / 12); v[69] = (float)(minute / 60); v[70] = (float)(second / 60);
        Array.Copy(state.Spectrum, 0, v, 40, EyeState.Bands);
    }

    void BindTexture(uint index, IntPtr view) { slot[0] = view; setTextures(context, index, 1, slot); }

    void Pass(IntPtr to, int width, int height, IntPtr shader) {
        slot[0] = to;
        setTargets(context, 1, slot, IntPtr.Zero);
        var viewport = new D3D.Viewport { Width = width, Height = height, MaxDepth = 1 };
        setViewports(context, 1, ref viewport);
        setPS(context, shader, IntPtr.Zero, 0);
    }

    void DrawFrame() {
        if (renderWidth != Width || renderHeight != Height) ResizeTarget();
        EnsureCells();
        UpdateTrack();
        bool timing = BeginTiming();
        FillValues();
        Marshal.Copy(values, 0, valueMemory, ValueCount);
        update(context, constant, 0, IntPtr.Zero, valueMemory, 0, 0);
        BindTexture(1, IntPtr.Zero);
        Pass(sceneTarget, gridWidth * 2, gridHeight * 3, scenePixel);
        setVS(context, vertex, IntPtr.Zero, 0);
        setTopology(context, 4);
        slot[0] = constant; setConstants(context, 0, 1, slot);
        slot[0] = sampler; setSamplers(context, 0, 1, slot);
        slot[0] = wrapSampler; setSamplers(context, 1, 1, slot);
        BindTexture(3, noiseView);
        BindTexture(5, matchView);
        draw(context, 3, 0);
        Pass(cellTarget, gridWidth, gridHeight, cellPixel);
        BindTexture(1, sceneView);
        draw(context, 3, 0);
        BindTexture(1, IntPtr.Zero);
        Pass(target, Width, Height, pixel);
        BindTexture(0, atlasView);
        BindTexture(1, cellView);
        BindTexture(2, trackView);
        BindTexture(4, oldTrackView == IntPtr.Zero ? trackView : oldTrackView);
        draw(context, 3, 0);
        if (timing) { endQuery(context, queryEnd); endQuery(context, queryDisjoint); queryPending = true; nextQuery = Stopwatch.GetTimestamp() + Stopwatch.Frequency; }
    }

    void SetupQueries() {
        D3D.CreateQuery create = D3D.Method<D3D.CreateQuery>(device, 24);
        var desc = new D3D.QueryDesc { Type = 3 };
        D3D.Check(create(device, ref desc, out queryDisjoint), "Zaman ölçümü");
        desc.Type = 2;
        D3D.Check(create(device, ref desc, out queryStart), "Zaman ölçümü");
        D3D.Check(create(device, ref desc, out queryEnd), "Zaman ölçümü");
        queryMemory = Marshal.AllocHGlobal(32);
        beginQuery = D3D.Method<D3D.BeginEnd>(context, 27);
        endQuery = D3D.Method<D3D.BeginEnd>(context, 28);
        getQuery = D3D.Method<D3D.GetData>(context, 29);
    }

    // Saniyede bir, sonucu beklemeden ölçer.
    bool BeginTiming() {
        if (queryPending) {
            if (getQuery(context, queryDisjoint, queryMemory, 16, 1) != 0 || getQuery(context, queryStart, IntPtr.Add(queryMemory, 16), 8, 1) != 0 || getQuery(context, queryEnd, IntPtr.Add(queryMemory, 24), 8, 1) != 0) return false;
            long frequency = Marshal.ReadInt64(queryMemory), elapsed = Marshal.ReadInt64(queryMemory, 24) - Marshal.ReadInt64(queryMemory, 16);
            if (Marshal.ReadInt32(queryMemory, 8) == 0 && frequency > 0 && elapsed >= 0) GpuMilliseconds = elapsed * 1000.0 / frequency;
            queryPending = false;
        }
        if (Stopwatch.GetTimestamp() < nextQuery) return false;
        beginQuery(context, queryDisjoint);
        endQuery(context, queryStart);
        return true;
    }

    public void ReleaseDevice() {
        ready = false;
        if (context != IntPtr.Zero) D3D.Method<D3D.ClearState>(context, 110)(context);
        D3D.Release(ref queryDisjoint); D3D.Release(ref queryStart); D3D.Release(ref queryEnd);
        ReleaseGrid();
        D3D.Release(ref noiseView); D3D.Release(ref noise); D3D.Release(ref matchView); D3D.Release(ref match);
        D3D.Release(ref scenePixel); D3D.Release(ref cellPixel); D3D.Release(ref wrapSampler);
        D3D.Release(ref trackView); D3D.Release(ref trackTexture); D3D.Release(ref oldTrackView); D3D.Release(ref oldTrackTexture);
        D3D.Release(ref target); D3D.Release(ref sampler);
        D3D.Release(ref constant); D3D.Release(ref pixel); D3D.Release(ref vertex);
        if (context != IntPtr.Zero) D3D.Method<D3D.Flush>(context, 111)(context);
        D3D.Release(ref chain); D3D.Release(ref context); D3D.Release(ref device);
        if (valueMemory != IntPtr.Zero) { Marshal.FreeHGlobal(valueMemory); valueMemory = IntPtr.Zero; }
        if (queryMemory != IntPtr.Zero) { Marshal.FreeHGlobal(queryMemory); queryMemory = IntPtr.Zero; }
        trackRevision = -1;
        nextQuery = 0;
        gridWidth = gridHeight = 0;
        queryPending = false;
    }

    public void SavePng(string path) {
        if (!ready) CreateDevice();
        DrawFrame();
        IntPtr staging = IntPtr.Zero, back = IntPtr.Zero;
        var desc = new D3D.TextureDesc { Width = (uint)Width, Height = (uint)Height, MipLevels = 1, ArraySize = 1, Format = R8G8B8A8, SampleCount = 1, Usage = 3, CPUAccessFlags = 0x20000 };
        try {
            D3D.Check(D3D.Method<D3D.CreateTexture>(device, 5)(device, ref desc, IntPtr.Zero, out staging), "Görüntü dokusu");
            Guid iid = D3D.TextureIID;
            D3D.Check(D3D.Method<D3D.GetBuffer>(chain, 9)(chain, 0, ref iid, out back), "Arka tampon");
            D3D.Method<D3D.CopyResource>(context, 47)(context, staging, back);
            D3D.Mapped mapped;
            D3D.Check(D3D.Method<D3D.Map>(context, 14)(context, staging, 0, 1, 0, out mapped), "Görüntü okuma");
            using (var bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppRgb)) {
                BitmapData bits = bitmap.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                var row = new byte[Width * 4];
                for (int y = 0; y < Height; y++) {
                    Marshal.Copy(IntPtr.Add(mapped.Data, y * (int)mapped.RowPitch), row, 0, row.Length);
                    for (int x = 0; x < row.Length; x += 4) { byte r = row[x]; row[x] = row[x + 2]; row[x + 2] = r; }
                    Marshal.Copy(row, 0, IntPtr.Add(bits.Scan0, y * bits.Stride), row.Length);
                }
                bitmap.UnlockBits(bits);
                bitmap.Save(path, ImageFormat.Png);
            }
            D3D.Method<D3D.Unmap>(context, 15)(context, staging, 0);
        } finally { D3D.Release(ref back); D3D.Release(ref staging); }
    }
}
}
