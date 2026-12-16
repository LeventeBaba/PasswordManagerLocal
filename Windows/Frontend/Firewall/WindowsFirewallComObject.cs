using System.Runtime.InteropServices;

namespace PasswordManagerLocal.Windows.Frontend.Firewall;

internal sealed unsafe class WindowsFirewallComObject(nint pointer) : IDisposable
{
    internal nint Pointer { get; private set; } = pointer;
    internal nint Method(int slot) => (*(nint**)Pointer)[slot];


    internal static WindowsFirewallComObject Create(Guid classId, Guid interfaceId)
    {
        Marshal.ThrowExceptionForHR(CoCreateInstance(in classId, 0, 1, in interfaceId, out var value));
        return new(value);
    }


    internal static WindowsFirewallComObject Query(nint value, Guid interfaceId)
    {
        nint queried = 0;
        var query = (delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)(*(nint**)value)[0];
        Marshal.ThrowExceptionForHR(query(value, &interfaceId, &queried));
        return new(queried);
    }


    internal int GetInteger(int slot)
    {
        var value = 0;
        Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, int*, int>)Method(slot))(Pointer, &value));
        return value;
    }


    internal int GetProfileInteger(int slot, int profile)
    {
        var value = 0;
        Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, int, int*, int>)Method(slot))(Pointer, profile, &value));
        return value;
    }


    internal bool GetBoolean(int slot)
    {
        short value = 0;
        Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, short*, int>)Method(slot))(Pointer, &value));
        return value != 0;
    }


    internal bool GetProfileBoolean(int slot, int profile)
    {
        short value = 0;
        Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, int, short*, int>)Method(slot))(Pointer, profile, &value));
        return value != 0;
    }


    internal string GetString(int slot)
    {
        nint value = 0;
        try
        {
            Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Method(slot))(Pointer, &value));
            return value == 0 ? string.Empty : Marshal.PtrToStringBSTR(value);
        }
        finally
        {
            if (value != 0)
                Marshal.FreeBSTR(value);
        }
    }


    internal WindowsFirewallComObject GetObject(int slot)
    {
        nint value = 0;
        Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Method(slot))(Pointer, &value));
        return new(value);
    }


    internal void SetString(int slot, string value)
    {
        var bstr = Marshal.StringToBSTR(value);
        try
        {
            Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, nint, int>)Method(slot))(Pointer, bstr));
        }
        finally { Marshal.FreeBSTR(bstr); }
    }


    internal void SetInteger(int slot, int value) =>
        Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, int, int>)Method(slot))(Pointer, value));


    internal void SetBoolean(int slot, bool value) =>
        Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, short, int>)Method(slot))(Pointer, value ? (short)-1 : (short)0));


    internal void Add(WindowsFirewallComObject rule) =>
        Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, nint, int>)Method(8))(Pointer, rule.Pointer));


    internal void Remove(string name) => SetString(9, name);


    public void Dispose()
    {
        if (Pointer == 0)
            return;
        ((delegate* unmanaged[Stdcall]<nint, uint>)Method(2))(Pointer);
        Pointer = 0;
    }


    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int CoCreateInstance(in Guid classId, nint outer, uint context, in Guid interfaceId, out nint value);
}
