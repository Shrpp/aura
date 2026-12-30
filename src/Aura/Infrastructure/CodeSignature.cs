using System.Security.Cryptography.X509Certificates;

namespace Aura;

/// <summary>Asks Windows whether a program is intact and who signed it.</summary>
internal static class CodeSignature
{
    private const uint NoInterface = 2;
    private const uint CheckOneFile = 1;
    private const uint KeepState = 1;
    private const uint ReleaseState = 2;

    /// <summary>Authenticode, the signature that Windows puts on programs.</summary>
    private static readonly Guid VerifyProgram = new("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileToCheck
    {
        public int Size;
        public string Path;
        public IntPtr Handle;
        public IntPtr KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustRequest
    {
        public int Size;
        public IntPtr PolicyData;
        public IntPtr ClientData;
        public uint Interface;
        public uint RevocationChecks;
        public uint Kind;
        public IntPtr File;
        public uint StateAction;
        public IntPtr State;
        public IntPtr Address;
        public uint ProviderFlags;
        public uint Context;
        public IntPtr SignatureSettings;
    }

    [DllImport("wintrust.dll")]
    private static extern int WinVerifyTrust(IntPtr window, in Guid action, ref TrustRequest data);

    /// <param name="organization">Name of the company in the certificate.</param>
    internal static bool IsSignedBy(string path, string organization)
    {
        if (!IsTrusted(path))
            return false;
        try
        {
#pragma warning disable SYSLIB0057 // There is no other way to read the signer of a program.
            using var signer = new X509Certificate2(X509Certificate.CreateFromSignedFile(path));
#pragma warning restore SYSLIB0057
            const string organizationOid = "2.5.4.10";
            return signer
                .SubjectName.EnumerateRelativeDistinguishedNames()
                .Any(part =>
                    part.GetSingleElementType().Value == organizationOid
                    && part.GetSingleElementValue() == organization
                );
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private static bool IsTrusted(string path)
    {
        var file = new FileToCheck { Size = Marshal.SizeOf<FileToCheck>(), Path = path };
        IntPtr filePointer = Marshal.AllocHGlobal(file.Size);
        Marshal.StructureToPtr(file, filePointer, false);
        var request = new TrustRequest
        {
            Size = Marshal.SizeOf<TrustRequest>(),
            Interface = NoInterface,
            Kind = CheckOneFile,
            File = filePointer,
            StateAction = KeepState,
        };
        try
        {
            return WinVerifyTrust(-1, VerifyProgram, ref request) == 0;
        }
        finally
        {
            request.StateAction = ReleaseState;
            _ = WinVerifyTrust(-1, VerifyProgram, ref request);
            Marshal.DestroyStructure<FileToCheck>(filePointer);
            Marshal.FreeHGlobal(filePointer);
        }
    }
}
