using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using static SteamCloudManager.UiLanguage;

namespace SteamCloudManager;

internal sealed class WindowsSteamLogin
{
    const string CredentialTarget = "SteamCloudManager/SteamLogin";
    const uint Generic = 1;
    const uint LocalMachine = 2;
    const int NotFound = 1168;
    const int MaxBlob = 2560;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Credential
    {
        public uint Flags, Type;
        public string Target, Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint BlobSize;
        public IntPtr Blob;
        public uint Persist, AttributeCount;
        public IntPtr Attributes;
        public string Alias, UserName;
    }

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool Read(string target, uint type, uint flags, out IntPtr credential);
    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool Write(ref Credential credential, uint flags);
    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool Delete(string target, uint type, uint flags);
    [DllImport("advapi32.dll", EntryPoint = "CredFree")]
    static extern void Free(IntPtr credential);

    internal SteamReader.SessionLogin? Load()
    {
        if (!Read(CredentialTarget, Generic, 0, out var pointer))
        {
            int code = Marshal.GetLastWin32Error();
            if (code == NotFound) return null;
            throw StorageError(code);
        }
        try
        {
            var credential = Marshal.PtrToStructure<Credential>(pointer);
            if (credential.BlobSize is 0 or > MaxBlob) return null;
            var bytes = new byte[credential.BlobSize];
            try
            {
                Marshal.Copy(credential.Blob, bytes, 0, bytes.Length);
                var login = JsonSerializer.Deserialize<SteamReader.SessionLogin>(bytes);
                return login != null && uint.TryParse(login.AccountId, out var id) && id != 0 &&
                    !string.IsNullOrWhiteSpace(login.AccountName) &&
                    !string.IsNullOrWhiteSpace(login.Token) ? login : null;
            }
            catch (JsonException) { return null; }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        finally { Free(pointer); }
    }

    internal void Save(SteamReader.SessionLogin login)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(login);
        try
        {
            if (bytes.Length > MaxBlob) throw StorageError(0);
            var pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                var value = new Credential
                {
                    Type = Generic,
                    Target = CredentialTarget,
                    UserName = login.AccountName,
                    Persist = LocalMachine,
                    BlobSize = (uint)bytes.Length,
                    Blob = pinned.AddrOfPinnedObject()
                };
                if (!Write(ref value, 0)) throw StorageError(Marshal.GetLastWin32Error());
            }
            finally { pinned.Free(); }
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    internal void Forget()
    {
        if (Delete(CredentialTarget, Generic, 0)) return;
        int code = Marshal.GetLastWin32Error();
        if (code != NotFound) throw StorageError(code);
    }

    static InvalidOperationException StorageError(int code) =>
        Error(message => new InvalidOperationException(message, new Win32Exception(code)),
            Text("Не удалось обновить сохранённый вход в диспетчере учётных данных Windows.",
                "Could not update the saved sign-in in Windows Credential Manager."));
}
