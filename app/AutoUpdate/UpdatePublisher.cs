using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace GHelper.AutoUpdate;

internal static class UpdatePublisher
{
    private static readonly Guid Authenticode = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileInfo
    {
        internal uint Size;
        [MarshalAs(UnmanagedType.LPWStr)] internal string Path;
        internal nint File;
        internal nint KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        internal uint Size;
        internal nint PolicyData, ClientData;
        internal uint UiChoice, RevocationChecks, UnionChoice;
        internal nint FileInfo;
        internal uint StateAction;
        internal nint StateData, UrlReference;
        internal uint Flags, UiContext;
        internal nint SignatureSettings;
    }

    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern int WinVerifyTrust(nint window, in Guid action, ref TrustData data);

    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern nint WTHelperProvDataFromStateData(nint state);

    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern nint WTHelperGetProvSignerFromChain(nint data, uint index, [MarshalAs(UnmanagedType.Bool)] bool counterSigner, uint counterIndex);

    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern nint WTHelperGetProvCertFromChain(nint signer, uint index);

    [StructLayout(LayoutKind.Sequential)]
    private struct ProviderCertPrefix
    {
        internal uint Size;
        internal nint Certificate;
    }

    internal static void VerifyInstaller(string path)
    {
        var metadata = typeof(UpdatePublisher).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>();
        var subject = metadata.FirstOrDefault(item => item.Key == "WinXoticPublisherSubject")?.Value;
        var issuer = metadata.FirstOrDefault(item => item.Key == "WinXoticPublisherIssuer")?.Value;
        if (string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(issuer))
            throw new IOException("This WinXotic Genesis build has no trusted update publisher configured.");

        var signer = VerifiedSigner(path);
        if (!signer.Subject.Equals(subject, StringComparison.Ordinal) ||
            !signer.Issuer.Equals(issuer, StringComparison.Ordinal))
            throw new IOException("The installer was signed by a different publisher.");
    }

    internal static void VerifyAsusPackage(string path)
    {
        var signer = VerifiedSigner(path);
        if (!string.Equals(signer.Name, "ASUSTeK COMPUTER INC.", StringComparison.OrdinalIgnoreCase))
            throw new IOException("The setup program is not signed by ASUS.");
    }

    private static (string Subject, string Issuer, string Name) VerifiedSigner(string path)
    {
        var file = new FileInfo { Size = (uint)Marshal.SizeOf<FileInfo>(), Path = Path.GetFullPath(path) };
        nint pointer = Marshal.AllocHGlobal(Marshal.SizeOf<FileInfo>());
        Marshal.StructureToPtr(file, pointer, false);
        var trust = new TrustData
        {
            Size = (uint)Marshal.SizeOf<TrustData>(),
            UiChoice = 2, RevocationChecks = 1, UnionChoice = 1,
            FileInfo = pointer, StateAction = 1, Flags = 0x80 | 0x2000
        };
        try
        {
            int result = WinVerifyTrust(-1, in Authenticode, ref trust);
            if (result != 0) throw new IOException($"Windows could not verify the installer signature (0x{result:X8}).");
            var data = WTHelperProvDataFromStateData(trust.StateData);
            var signer = data == 0 ? 0 : WTHelperGetProvSignerFromChain(data, 0, false, 0);
            var cert = signer == 0 ? 0 : WTHelperGetProvCertFromChain(signer, 0);
            var timestamp = signer == 0 ? 0 : WTHelperGetProvSignerFromChain(data, 0, true, 0);
            if (cert == 0 || timestamp == 0) throw new IOException("The installer lacks a verified signer or timestamp.");
            var context = Marshal.PtrToStructure<ProviderCertPrefix>(cert).Certificate;
            if (context == 0) throw new IOException("The installer signer certificate is unavailable.");
            using var publisher = new X509Certificate2(context);
            return (publisher.Subject, publisher.Issuer, publisher.GetNameInfo(X509NameType.SimpleName, false));
        }
        finally
        {
            trust.StateAction = 2;
            WinVerifyTrust(-1, in Authenticode, ref trust);
            Marshal.DestroyStructure<FileInfo>(pointer);
            Marshal.FreeHGlobal(pointer);
        }
    }
}
