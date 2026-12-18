using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace IRLMMO.Desktop;

internal sealed class RememberedCredentials(string email, string password)
{
    public string Email { get; } = email;
    public string Password { get; } = password;
}

internal interface ICredentialStore
{
    RememberedCredentials? Read();
    void Save(RememberedCredentials credentials);
    void Forget();
}

// A per-Windows-user, machine-local generic credential. Store one account per
// configured HTTPS origin. No access token, MFA code or challenge is persisted.
internal sealed class WindowsCredentialStore : ICredentialStore
{
    private const uint Generic = 1;
    private const uint LocalMachine = 2;
    private const int NotFound = 1168;
    private const int MaxBlobBytes = 5 * 512;
    private readonly string target;

    public WindowsCredentialStore(Uri origin)
    {
        if (origin.Scheme != Uri.UriSchemeHttps) throw new ArgumentException("Remembered sign-in requires an HTTPS game server.");
        target = "IRLMMO.Desktop/SignIn/v1/" + origin.GetLeftPart(UriPartial.Authority);
    }

    public RememberedCredentials? Read()
    {
        if (!CredReadW(target, Generic, 0, out var pointer))
        {
            var error = Marshal.GetLastWin32Error();
            if (error == NotFound) return null;
            throw new Win32Exception(error);
        }
        NativeCredential entry = default;
        try
        {
            entry = Marshal.PtrToStructure<NativeCredential>(pointer);
            var email = Marshal.PtrToStringUni(entry.UserName);
            if (string.IsNullOrWhiteSpace(email) || entry.Blob == IntPtr.Zero || entry.BlobSize == 0 || entry.BlobSize > MaxBlobBytes || entry.BlobSize % 2 != 0)
                throw new InvalidOperationException("The saved sign-in is invalid. Forget it and sign in again.");
            var password = Marshal.PtrToStringUni(entry.Blob, checked((int)entry.BlobSize / 2));
            if (string.IsNullOrEmpty(password)) throw new InvalidOperationException("The saved sign-in is empty.");
            return new(email, password);
        }
        finally
        {
            if (entry.Blob != IntPtr.Zero && entry.BlobSize <= MaxBlobBytes) Zero(entry.Blob, (int)entry.BlobSize);
            CredFree(pointer);
        }
    }

    public void Save(RememberedCredentials credentials)
    {
        var size = checked(credentials.Password.Length * sizeof(char));
        if (size is <= 0 or > MaxBlobBytes || string.IsNullOrWhiteSpace(credentials.Email) || credentials.Email.Length > 512 || credentials.Email.Contains('\0'))
            throw new ArgumentException("This sign-in cannot be saved in Windows Credential Manager.");
        var entry = new NativeCredential { Type = Generic, Persist = LocalMachine, BlobSize = (uint)size };
        try
        {
            entry.TargetName = Marshal.StringToCoTaskMemUni(target);
            entry.UserName = Marshal.StringToCoTaskMemUni(credentials.Email);
            entry.Blob = Marshal.StringToCoTaskMemUni(credentials.Password);
            if (!CredWriteW(ref entry, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        finally
        {
            if (entry.Blob != IntPtr.Zero) { Zero(entry.Blob, size + sizeof(char)); Marshal.FreeCoTaskMem(entry.Blob); }
            if (entry.UserName != IntPtr.Zero) Marshal.FreeCoTaskMem(entry.UserName);
            if (entry.TargetName != IntPtr.Zero) Marshal.FreeCoTaskMem(entry.TargetName);
        }
    }

    public void Forget()
    {
        if (CredDeleteW(target, Generic, 0)) return;
        var error = Marshal.GetLastWin32Error();
        if (error != NotFound) throw new Win32Exception(error);
    }

    private static void Zero(IntPtr memory, int size)
    { for (var i = 0; i < size; i++) Marshal.WriteByte(memory, i, 0); }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeCredential
    {
        public uint Flags, Type;
        public IntPtr TargetName, Comment;
        public FILETIME LastWritten;
        public uint BlobSize;
        public IntPtr Blob;
        public uint Persist, AttributeCount;
        public IntPtr Attributes, TargetAlias, UserName;
    }
    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredReadW(string target, uint type, uint flags, out IntPtr credential);
    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredWriteW(ref NativeCredential credential, uint flags);
    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredDeleteW(string target, uint type, uint flags);
    [DllImport("advapi32.dll", ExactSpelling = true)]
    private static extern void CredFree(IntPtr credential);
}
