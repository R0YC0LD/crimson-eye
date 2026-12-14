using System;
using System.Runtime.InteropServices;

namespace CrimsonEye {
// d3d11.dll ve dxgi.dll arayüzlerinin kullanılan bölümü; sayılar COM tablosundaki yöntem sırasıdır.
public class D3DException:Exception {public D3DException(string message):base(message){}}

static class D3D {
    public static Guid TextureIID=new Guid("6F15AAF2-D208-4E89-9AB4-489535D34F9C");
    [StructLayout(LayoutKind.Sequential)]public struct SwapDesc{public uint Width,Height,RefreshNumerator,RefreshDenominator,Format,Scanline,Scaling,SampleCount,SampleQuality,BufferUsage,BufferCount;public IntPtr Window;public int Windowed;public uint SwapEffect,Flags;}
    [StructLayout(LayoutKind.Sequential)]public struct TextureDesc{public uint Width,Height,MipLevels,ArraySize,Format,SampleCount,SampleQuality,Usage,BindFlags,CPUAccessFlags,MiscFlags;}
    [StructLayout(LayoutKind.Sequential)]public struct BufferDesc{public uint ByteWidth,Usage,BindFlags,CPUAccessFlags,MiscFlags,StructureByteStride;}
    [StructLayout(LayoutKind.Sequential)]public struct SubresourceData{public IntPtr Data;public uint Pitch,SlicePitch;}
    [StructLayout(LayoutKind.Sequential)]public struct SamplerDesc{public uint Filter,AddressU,AddressV,AddressW;public float MipLODBias;public uint MaxAnisotropy,ComparisonFunc;public float B0,B1,B2,B3,MinLOD,MaxLOD;}
    [StructLayout(LayoutKind.Sequential)]public struct Viewport{public float X,Y,Width,Height,MinDepth,MaxDepth;}
    [StructLayout(LayoutKind.Sequential)]public struct Mapped{public IntPtr Data;public uint RowPitch,DepthPitch;}
    [StructLayout(LayoutKind.Sequential)]public struct QueryDesc{public uint Type,Flags;}
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]public struct AdapterDesc{[MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string Description;public uint VendorId,DeviceId,SubsysId,Revision;public UIntPtr DedicatedVideoMemory,DedicatedSystemMemory,SharedSystemMemory;public uint LuidLow,LuidHigh;}
    [DllImport("d3d11.dll",CallingConvention=CallingConvention.StdCall)]public static extern int D3D11CreateDeviceAndSwapChain(IntPtr adapter,uint type,IntPtr software,uint flags,IntPtr levels,uint numLevels,uint sdk,ref SwapDesc desc,out IntPtr swap,out IntPtr device,out uint level,out IntPtr context);
    public static T Method<T>(IntPtr obj,int index) where T:class {return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj),index*IntPtr.Size),typeof(T))as T;}
    public static void Check(int hr,string action){if(hr<0)throw new D3DException(action+": 0x"+hr.ToString("X8"));}
    public static void Release(ref IntPtr obj){if(obj!=IntPtr.Zero){Marshal.Release(obj);obj=IntPtr.Zero;}}
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate int CreateShader(IntPtr self,IntPtr bytes,UIntPtr length,IntPtr linkage,out IntPtr shader);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate int CreateBuffer(IntPtr self,ref BufferDesc desc,IntPtr initial,out IntPtr buffer);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate int CreateTexture(IntPtr self,ref TextureDesc desc,IntPtr initial,out IntPtr texture);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate int CreateView(IntPtr self,IntPtr resource,IntPtr desc,out IntPtr view);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate int CreateSampler(IntPtr self,ref SamplerDesc desc,out IntPtr sampler);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate int GetBuffer(IntPtr self,uint index,ref Guid iid,out IntPtr buffer);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate int ResizeBuffers(IntPtr self,uint count,uint width,uint height,uint format,uint flags);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate int Present(IntPtr self,uint interval,uint flags);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate void UpdateSubresource(IntPtr self,IntPtr resource,uint subresource,IntPtr box,IntPtr data,uint pitch,uint depthPitch);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate void SetShader(IntPtr self,IntPtr shader,IntPtr instances,uint count);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate void SetSlots(IntPtr self,uint start,uint count,[In]IntPtr[] slots);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate void SetTargets(IntPtr self,uint count,[In]IntPtr[] targets,IntPtr depth);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate void SetViewports(IntPtr self,uint count,ref Viewport viewport);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate void SetTopology(IntPtr self,uint topology);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate void Draw(IntPtr self,uint count,uint start);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate void CopyResource(IntPtr self,IntPtr dest,IntPtr src);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate int Map(IntPtr self,IntPtr resource,uint subresource,uint type,uint flags,out Mapped mapped);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate void Unmap(IntPtr self,IntPtr resource,uint subresource);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate void ClearState(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate void Flush(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate int GetAdapter(IntPtr self,out IntPtr adapter);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate int GetAdapterDesc(IntPtr self,out AdapterDesc desc);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate int CreateQuery(IntPtr self,ref QueryDesc desc,out IntPtr query);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate void BeginEnd(IntPtr self,IntPtr query);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]public delegate int GetData(IntPtr self,IntPtr query,IntPtr data,uint size,uint flags);
}
}
