using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// Derleme aracı: eye.hlsl dosyasını uygulamaya gömülen .cso dosyalarına çevirir.
static class ShaderCompiler {
    const uint OptimizationLevel3 = 1 << 15;

    [DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi)] static extern int D3DCompile(byte[] source, UIntPtr length, string name, IntPtr defines, IntPtr includes, string entry, string target, uint flags, uint effects, out IntPtr code, out IntPtr errors);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr GetPointer(IntPtr blob);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate UIntPtr GetSize(IntPtr blob);

    static T Method<T>(IntPtr blob, int index) where T : class { return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(blob), index * IntPtr.Size), typeof(T)) as T; }

    static byte[] Bytes(IntPtr blob) {
        var bytes = new byte[(int)Method<GetSize>(blob, 4)(blob)];
        Marshal.Copy(Method<GetPointer>(blob, 3)(blob), bytes, 0, bytes.Length);
        return bytes;
    }

    static int Main(string[] args) {
        byte[] source = File.ReadAllBytes(Path.Combine(args[0], "eye.hlsl"));
        string[,] shaders = { {"VS", "vs_5_0", "eye-vs.cso"}, {"PS", "ps_5_0", "eye-ps.cso"}, {"Scene", "ps_5_0", "eye-scene.cso"}, {"Cells", "ps_5_0", "eye-cells.cso"} };
        for (int i = 0; i < shaders.GetLength(0); i++) {
            IntPtr code, errors;
            int hr = D3DCompile(source, (UIntPtr)source.Length, "eye.hlsl", IntPtr.Zero, IntPtr.Zero, shaders[i, 0], shaders[i, 1], OptimizationLevel3, 0, out code, out errors);
            if (errors != IntPtr.Zero) Console.Error.WriteLine(Encoding.ASCII.GetString(Bytes(errors)));
            if (hr < 0) return 1;
            File.WriteAllBytes(Path.Combine(args[1], shaders[i, 2]), Bytes(code));
        }
        return 0;
    }
}
