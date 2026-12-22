// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
// Definizioni COM di Media Foundation (codificatore/decodificatore H.264 di Windows).
// Le interfacce derivano da NAudio 2.2.1 (MIT License, Copyright 2020 Mark Heath),
// copiate qui per non dipendere da tipi interni di NAudio.
// ReSharper disable InconsistentNaming
#pragma warning disable CS0649, CS0169, CS8981, IDE1006
using System.Runtime.InteropServices;
using System.Text;

namespace Concilium.Mf
{
    /// <summary>Segnaposto: non viene mai chiamato, serve solo a mantenere corretta la tabella dei metodi di IMFTransform.</summary>
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("DF598932-F10C-4E39-BBA2-C308F101DAA3")]
    public interface IMFMediaEvent { }
}

namespace Concilium.Mf
{
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("2CD2D921-C447-44A7-A13C-4ADABFC247E3")]
    public interface IMFAttributes
    {
        void GetItem([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [In, Out] IntPtr pValue);
        void GetItemType([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out int pType);
        void CompareItem([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, IntPtr value, [MarshalAs(UnmanagedType.Bool)] out bool pbResult);
        void Compare([MarshalAs(UnmanagedType.Interface)] IMFAttributes pTheirs, int matchType, [MarshalAs(UnmanagedType.Bool)] out bool pbResult);
        void GetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out int punValue);
        void GetUINT64([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out long punValue);
        void GetDouble([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out double pfValue);
        void GetGUID([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out Guid pguidValue);
        void GetStringLength([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out int pcchLength);
        void GetString([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pwszValue, int cchBufSize,
                       out int pcchLength);
        void GetAllocatedString([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [MarshalAs(UnmanagedType.LPWStr)] out string ppwszValue,
                                out int pcchLength);
        void GetBlobSize([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out int pcbBlobSize);
        void GetBlob([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [Out, MarshalAs(UnmanagedType.LPArray)] byte[] pBuf, int cbBufSize,
                     out int pcbBlobSize);
        void GetAllocatedBlob([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out IntPtr ip, out int pcbSize);
        void GetUnknown([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [In, MarshalAs(UnmanagedType.LPStruct)] Guid riid,
                        [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        void SetItem([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, IntPtr Value);
        void DeleteItem([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey);
        void DeleteAllItems();
        void SetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, int unValue);
        void SetUINT64([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, long unValue);
        void SetDouble([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, double fValue);
        void SetGUID([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [In, MarshalAs(UnmanagedType.LPStruct)] Guid guidValue);
        void SetString([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [In, MarshalAs(UnmanagedType.LPWStr)] string wszValue);
        void SetBlob([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] byte[] pBuf,
                     int cbBufSize);
        void SetUnknown([MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [In, MarshalAs(UnmanagedType.IUnknown)] object pUnknown);
        void LockStore();
        void UnlockStore();
        void GetCount(out int pcItems);
        void GetItemByIndex(int unIndex, out Guid pGuidKey, [In, Out] IntPtr pValue);
        void CopyAllItems([In, MarshalAs(UnmanagedType.Interface)] IMFAttributes pDest);
    }
}

namespace Concilium.Mf
{
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("44AE0FA8-EA31-4109-8D2E-4CAE4997C555")]
    public interface IMFMediaType : IMFAttributes
    {
        new void GetItem([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [In, Out] IntPtr pValue);
        new void GetItemType([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out int pType);
        new void CompareItem([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, IntPtr value, [MarshalAs(UnmanagedType.Bool)] out bool pbResult);
        new void Compare([MarshalAs(UnmanagedType.Interface)] IMFAttributes pTheirs, int matchType, [MarshalAs(UnmanagedType.Bool)] out bool pbResult);
        new void GetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out int punValue);
        new void GetUINT64([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out long punValue);
        new void GetDouble([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out double pfValue);
        new void GetGUID([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out Guid pguidValue);
        new void GetStringLength([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out int pcchLength);
        new void GetString([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pwszValue, int cchBufSize,
                       out int pcchLength);
        new void GetAllocatedString([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [MarshalAs(UnmanagedType.LPWStr)] out string ppwszValue,
                                out int pcchLength);
        new void GetBlobSize([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out int pcbBlobSize);
        new void GetBlob([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [Out, MarshalAs(UnmanagedType.LPArray)] byte[] pBuf, int cbBufSize,
                     out int pcbBlobSize);
        new void GetAllocatedBlob([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out IntPtr ip, out int pcbSize);
        new void GetUnknown([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [In, MarshalAs(UnmanagedType.LPStruct)] Guid riid,
                        [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        new void SetItem([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, IntPtr value);
        new void DeleteItem([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey);
        new void DeleteAllItems();
        new void SetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, int unValue);
        new void SetUINT64([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, long unValue);
        new void SetDouble([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, double fValue);
        new void SetGUID([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [In, MarshalAs(UnmanagedType.LPStruct)] Guid guidValue);
        new void SetString([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [In, MarshalAs(UnmanagedType.LPWStr)] string wszValue);
        new void SetBlob([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] byte[] pBuf,
                     int cbBufSize);
        new void SetUnknown([MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [In, MarshalAs(UnmanagedType.IUnknown)] object pUnknown);
        new void LockStore();
        new void UnlockStore();
        new void GetCount(out int pcItems);
        new void GetItemByIndex(int unIndex, out Guid pGuidKey, [In, Out] IntPtr pValue);
        new void CopyAllItems([In, MarshalAs(UnmanagedType.Interface)] IMFAttributes pDest);
        void GetMajorType(out Guid pguidMajorType);
        void IsCompressedFormat([MarshalAs(UnmanagedType.Bool)] out bool pfCompressed);
        [PreserveSig]
        int IsEqual([In, MarshalAs(UnmanagedType.Interface)] IMFMediaType pIMediaType, ref int pdwFlags);
        void GetRepresentation([In] Guid guidRepresentation, ref IntPtr ppvRepresentation);
        void FreeRepresentation([In] Guid guidRepresentation, [In] IntPtr pvRepresentation);
    }
}

namespace Concilium.Mf
{
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4")]
    public interface IMFSample : IMFAttributes
    {
        new void GetItem([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [In, Out] IntPtr pValue);
        new void GetItemType([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out int pType);
        new void CompareItem([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, IntPtr value, [MarshalAs(UnmanagedType.Bool)] out bool pbResult);
        new void Compare([MarshalAs(UnmanagedType.Interface)] IMFAttributes pTheirs, int matchType, [MarshalAs(UnmanagedType.Bool)] out bool pbResult);
        new void GetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out int punValue);
        new void GetUINT64([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out long punValue);
        new void GetDouble([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out double pfValue);
        new void GetGUID([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out Guid pguidValue);
        new void GetStringLength([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out int pcchLength);
        new void GetString([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pwszValue, int cchBufSize,
                       out int pcchLength);
        new void GetAllocatedString([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [MarshalAs(UnmanagedType.LPWStr)] out string ppwszValue,
                                out int pcchLength);
        new void GetBlobSize([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out int pcbBlobSize);
        new void GetBlob([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [Out, MarshalAs(UnmanagedType.LPArray)] byte[] pBuf, int cbBufSize,
                     out int pcbBlobSize);
        new void GetAllocatedBlob([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, out IntPtr ip, out int pcbSize);
        new void GetUnknown([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [In, MarshalAs(UnmanagedType.LPStruct)] Guid riid,
                        [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        new void SetItem([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, IntPtr value);
        new void DeleteItem([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey);
        new void DeleteAllItems();
        new void SetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, int unValue);
        new void SetUINT64([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, long unValue);
        new void SetDouble([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, double fValue);
        new void SetGUID([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [In, MarshalAs(UnmanagedType.LPStruct)] Guid guidValue);
        new void SetString([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [In, MarshalAs(UnmanagedType.LPWStr)] string wszValue);
        new void SetBlob([In, MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] byte[] pBuf,
                     int cbBufSize);
        new void SetUnknown([MarshalAs(UnmanagedType.LPStruct)] Guid guidKey, [In, MarshalAs(UnmanagedType.IUnknown)] object pUnknown);
        new void LockStore();
        new void UnlockStore();
        new void GetCount(out int pcItems);
        new void GetItemByIndex(int unIndex, out Guid pGuidKey, [In, Out] IntPtr pValue);
        new void CopyAllItems([In, MarshalAs(UnmanagedType.Interface)] IMFAttributes pDest);
        void GetSampleFlags(out int pdwSampleFlags);
        void SetSampleFlags(int dwSampleFlags);
        void GetSampleTime(out long phnsSampletime);
        void SetSampleTime(long hnsSampleTime);
        void GetSampleDuration(out long phnsSampleDuration);
        void SetSampleDuration(long hnsSampleDuration);
        void GetBufferCount(out int pdwBufferCount);
        void GetBufferByIndex(int dwIndex, out IMFMediaBuffer ppBuffer);
        void ConvertToContiguousBuffer(out IMFMediaBuffer ppBuffer);
        void AddBuffer(IMFMediaBuffer pBuffer);
        void RemoveBufferByIndex(int dwIndex);
        void RemoveAllBuffers();
        void GetTotalLength(out int pcbTotalLength);
        void CopyToBuffer(IMFMediaBuffer pBuffer);
    }
}

namespace Concilium.Mf
{
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("045FA593-8799-42b8-BC8D-8968C6453507")]
    public interface IMFMediaBuffer
    {
        void Lock(out IntPtr ppbBuffer, out int pcbMaxLength, out int pcbCurrentLength);
        void Unlock();
        void GetCurrentLength(out int pcbCurrentLength);
        void SetCurrentLength(int cbCurrentLength);
        void GetMaxLength(out int pcbMaxLength);
    }
}

namespace Concilium.Mf
{
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("bf94c121-5b05-4e6f-8000-ba598961414d")]
    public interface IMFTransform
    {
        void GetStreamLimits([Out] out int pdwInputMinimum, [Out] out int pdwInputMaximum, [Out] out int pdwOutputMinimum, [Out] out int pdwOutputMaximum);
        void GetStreamCount([Out] out int pcInputStreams, [Out] out int pcOutputStreams);
        void GetStreamIds([In] int dwInputIdArraySize, [In, Out] IntPtr pdwInputIDs, [In] int dwOutputIdArraySize, [In, Out] IntPtr pdwOutputIDs);
        void GetInputStreamInfo([In] int dwInputStreamId, [Out] out MFT_INPUT_STREAM_INFO pStreamInfo);
        void GetOutputStreamInfo([In] int dwOutputStreamId, [Out] out MFT_OUTPUT_STREAM_INFO pStreamInfo);
        void GetAttributes([Out] out IMFAttributes pAttributes);
        void GetInputStreamAttributes([In] int dwInputStreamId, [Out] out IMFAttributes pAttributes);
        void GetOutputStreamAttributes([In] int dwOutputStreamId, [Out] out IMFAttributes pAttributes);
        void DeleteInputStream([In] int dwOutputStreamId);
        void AddInputStreams([In] int cStreams, [In] IntPtr adwStreamIDs);
        void GetInputAvailableType([In] int dwInputStreamId, [In] int dwTypeIndex, [Out] out IMFMediaType ppType);
        void GetOutputAvailableType([In] int dwOutputStreamId, [In] int dwTypeIndex, [Out] out IMFMediaType ppType);
        void SetInputType([In] int dwInputStreamId, [In] IMFMediaType pType, [In] _MFT_SET_TYPE_FLAGS dwFlags);
        void SetOutputType([In] int dwOutputStreamId, [In] IMFMediaType pType, [In] _MFT_SET_TYPE_FLAGS dwFlags);
        void GetInputCurrentType([In] int dwInputStreamId, [Out] out IMFMediaType ppType);
        void GetOutputCurrentType([In] int dwOutputStreamId, [Out] out IMFMediaType ppType);
        void GetInputStatus([In] int dwInputStreamId, [Out] out _MFT_INPUT_STATUS_FLAGS pdwFlags);
        void GetOutputStatus([In] int dwInputStreamId, [Out] out _MFT_OUTPUT_STATUS_FLAGS pdwFlags);
        void SetOutputBounds([In] long hnsLowerBound, [In] long hnsUpperBound);
        void ProcessEvent([In] int dwInputStreamId, [In] IMFMediaEvent pEvent);
        void ProcessMessage([In] MFT_MESSAGE_TYPE eMessage, [In] IntPtr ulParam);
        void ProcessInput([In] int dwInputStreamId, [In] IMFSample pSample, int dwFlags);
        [PreserveSig]
        int ProcessOutput([In] _MFT_PROCESS_OUTPUT_FLAGS dwFlags, 
                           [In] int cOutputBufferCount,
                           [In, Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] MFT_OUTPUT_DATA_BUFFER[] pOutputSamples,
                           [Out] out _MFT_PROCESS_OUTPUT_STATUS pdwStatus);
    }
}

namespace Concilium.Mf
{
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("5BC8A76B-869A-46A3-9B03-FA218A66AEBE")]
    public interface IMFCollection
    {
        void GetElementCount(out int pcElements);
        void GetElement([In] int dwElementIndex, [Out, MarshalAs(UnmanagedType.IUnknown)] out object ppUnkElement);
        void AddElement([In, MarshalAs(UnmanagedType.IUnknown)] object pUnkElement);
        void RemoveElement([In] int dwElementIndex, [Out, MarshalAs(UnmanagedType.IUnknown)] out object ppUnkElement);
        void InsertElementAt([In] int dwIndex, [In, MarshalAs(UnmanagedType.IUnknown)] object pUnknown);
        void RemoveAllElements();
    }
}

namespace Concilium.Mf
{
    [StructLayout(LayoutKind.Sequential)]
    public struct MFT_OUTPUT_DATA_BUFFER
    {
        public int dwStreamID;
        public IMFSample pSample;
        public _MFT_OUTPUT_DATA_BUFFER_FLAGS dwStatus;
        public IMFCollection pEvents;
    }
}

namespace Concilium.Mf
{
    [StructLayout(LayoutKind.Sequential)]
    public struct MFT_INPUT_STREAM_INFO
    {
        public long hnsMaxLatency;
        public _MFT_INPUT_STREAM_INFO_FLAGS dwFlags;
        public int cbSize;
        public int cbMaxLookahead;
        public int cbAlignment;
    }
}

namespace Concilium.Mf
{
    [StructLayout(LayoutKind.Sequential)]
    public struct MFT_OUTPUT_STREAM_INFO 
    {
        public _MFT_OUTPUT_STREAM_INFO_FLAGS dwFlags;
        public int cbSize;
        public int cbAlignment;
    }
}

namespace Concilium.Mf
{
    public enum MFT_MESSAGE_TYPE
    {
        MFT_MESSAGE_COMMAND_FLUSH           = 0x00000000,
        MFT_MESSAGE_COMMAND_DRAIN           = 0x00000001,
        MFT_MESSAGE_SET_D3D_MANAGER         = 0x00000002,
        MFT_MESSAGE_DROP_SAMPLES            = 0x00000003,
        MFT_MESSAGE_COMMAND_TICK            = 0x00000004,
        MFT_MESSAGE_NOTIFY_BEGIN_STREAMING  = 0x10000000,
        MFT_MESSAGE_NOTIFY_END_STREAMING    = 0x10000001,
        MFT_MESSAGE_NOTIFY_END_OF_STREAM    = 0x10000002,
        MFT_MESSAGE_NOTIFY_START_OF_STREAM  = 0x10000003,
        MFT_MESSAGE_COMMAND_MARKER          = 0x20000000
    }
}

namespace Concilium.Mf
{
    [Flags]
    public enum _MFT_SET_TYPE_FLAGS
    {
        None = 0,
        MFT_SET_TYPE_TEST_ONLY = 0x00000001
    }
}

namespace Concilium.Mf
{
    [Flags]
    public enum _MFT_INPUT_STATUS_FLAGS
    {
        None = 0,
        MFT_INPUT_STATUS_ACCEPT_DATA = 0x00000001
    }
}

namespace Concilium.Mf
{
    [Flags]
    public enum _MFT_OUTPUT_STATUS_FLAGS
    {
        None = 0,
        MFT_OUTPUT_STATUS_SAMPLE_READY = 0x00000001
    }
}

namespace Concilium.Mf
{
    [Flags]
    public enum _MFT_PROCESS_OUTPUT_FLAGS
    {
        None,
        MFT_PROCESS_OUTPUT_DISCARD_WHEN_NO_BUFFER = 0x00000001,
        MFT_PROCESS_OUTPUT_REGENERATE_LAST_OUTPUT = 0x00000002 
    }
}

namespace Concilium.Mf
{
    [Flags]
    public enum _MFT_PROCESS_OUTPUT_STATUS
    {
        None = 0, 
        MFT_PROCESS_OUTPUT_STATUS_NEW_STREAMS = 0x00000100
    }
}

namespace Concilium.Mf
{
    [Flags]
    public enum _MFT_OUTPUT_STREAM_INFO_FLAGS
    {
        None = 0,
        MFT_OUTPUT_STREAM_WHOLE_SAMPLES             = 0x00000001, 
        MFT_OUTPUT_STREAM_SINGLE_SAMPLE_PER_BUFFER  = 0x00000002, 
        MFT_OUTPUT_STREAM_FIXED_SAMPLE_SIZE         = 0x00000004, 
        MFT_OUTPUT_STREAM_DISCARDABLE               = 0x00000008, 
        MFT_OUTPUT_STREAM_OPTIONAL                  = 0x00000010, 
        MFT_OUTPUT_STREAM_PROVIDES_SAMPLES          = 0x00000100, 
        MFT_OUTPUT_STREAM_CAN_PROVIDE_SAMPLES       = 0x00000200, 
        MFT_OUTPUT_STREAM_LAZY_READ                 = 0x00000400, 
        MFT_OUTPUT_STREAM_REMOVABLE                 = 0x00000800 
    }
}

namespace Concilium.Mf
{
    [Flags]
    public enum _MFT_INPUT_STREAM_INFO_FLAGS
    {
        None = 0,
        MFT_INPUT_STREAM_WHOLE_SAMPLES = 0x00000001,
        MFT_INPUT_STREAM_SINGLE_SAMPLE_PER_BUFFER = 0x00000002,
        MFT_INPUT_STREAM_FIXED_SAMPLE_SIZE = 0x00000004,
        MFT_INPUT_STREAM_HOLDS_BUFFERS = 0x00000008,
        MFT_INPUT_STREAM_DOES_NOT_ADDREF = 0x00000100,
        MFT_INPUT_STREAM_REMOVABLE = 0x00000200,
        MFT_INPUT_STREAM_OPTIONAL = 0x00000400,
        MFT_INPUT_STREAM_PROCESSES_IN_PLACE = 0x00000800
    }
}

namespace Concilium.Mf
{
    [Flags]
    public enum _MFT_OUTPUT_DATA_BUFFER_FLAGS
    {
        None = 0,
        MFT_OUTPUT_DATA_BUFFER_INCOMPLETE = 0x01000000,
        MFT_OUTPUT_DATA_BUFFER_FORMAT_CHANGE = 0x00000100,
        MFT_OUTPUT_DATA_BUFFER_STREAM_END = 0x00000200,
        MFT_OUTPUT_DATA_BUFFER_NO_SAMPLE = 0x00000300
    };
}

namespace Concilium.Mf
{
    /// <summary>L'evento vero e proprio (la versione vuota IMFMediaEvent serve solo a IMFTransform): serve per i codificatori hardware, che avvisano con eventi.</summary>
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("DF598932-F10C-4E39-BBA2-C308F101DAA3")]
    public interface IMFMediaEventFull : IMFAttributes
    {
        void GetEventType(out int pmet);
        void GetExtendedType(out Guid pguidExtendedType);
        void GetStatus(out int phrStatus);
        void GetValue(IntPtr pvValue);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("2CD0BD52-BCD5-4B89-B62C-EADC0C031E7D")]
    public interface IMFMediaEventGenerator
    {
        [PreserveSig] int GetEvent(int dwFlags, out IMFMediaEventFull ppEvent);
        [PreserveSig] int BeginGetEvent(IntPtr pCallback, IntPtr punkState);
        [PreserveSig] int EndGetEvent(IntPtr pResult, out IMFMediaEventFull ppEvent);
        [PreserveSig] int QueueEvent(int met, [In, MarshalAs(UnmanagedType.LPStruct)] Guid guidExtendedType, int hrStatus, IntPtr pvValue);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("7FEE9E9A-4A89-47a6-899C-B6A53A70FB67")]
    public interface IMFActivate : IMFAttributes
    {
        void ActivateObject([In, MarshalAs(UnmanagedType.LPStruct)] Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        void ShutdownObject();
        void DetachObject();
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MFT_REGISTER_TYPE_INFO
    {
        public Guid guidMajorType;
        public Guid guidSubtype;
    }
}
