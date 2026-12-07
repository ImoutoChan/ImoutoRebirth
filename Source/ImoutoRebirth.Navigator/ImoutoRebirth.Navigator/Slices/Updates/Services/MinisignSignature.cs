using System.IO;
using System.Text;
using Org.BouncyCastle.Crypto.Digests;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace ImoutoRebirth.Navigator.Slices.Updates.Services;

internal static class MinisignSignature
{
    private const int KeyIdOffset = 2;
    private const int KeyIdLength = 8;
    private const int PayloadOffset = KeyIdOffset + KeyIdLength;
    private const int SignatureLength = 64;

    public static async Task<bool> VerifyAsync(
        Stream file,
        string signature,
        string publicKey,
        string expectedFileName,
        CancellationToken ct)
    {
        using var reader = new StringReader(signature);
        var untrustedComment = reader.ReadLine();
        var fileSignature = reader.ReadLine();
        var trustedComment = reader.ReadLine();
        var commentSignature = reader.ReadLine();

        if (untrustedComment?.StartsWith("untrusted comment: ", StringComparison.Ordinal) != true
            || trustedComment != "trusted comment: " + expectedFileName
            || reader.ReadLine() is not null)
        {
            return false;
        }

        var publicKeyBytes = new byte[PayloadOffset + Ed25519PublicKeyParameters.KeySize];
        var fileSignatureBytes = new byte[PayloadOffset + SignatureLength];
        var commentSignatureBytes = new byte[SignatureLength];
        if (!Decode(publicKey, publicKeyBytes)
            || !Decode(fileSignature, fileSignatureBytes)
            || !Decode(commentSignature, commentSignatureBytes)
            || !publicKeyBytes.AsSpan(0, KeyIdOffset).SequenceEqual("Ed"u8)
            || !fileSignatureBytes.AsSpan(0, KeyIdOffset).SequenceEqual("ED"u8)
            || !publicKeyBytes.AsSpan(KeyIdOffset, KeyIdLength)
                .SequenceEqual(fileSignatureBytes.AsSpan(KeyIdOffset, KeyIdLength)))
        {
            return false;
        }

        var signer = new Ed25519Signer();
        var key = new Ed25519PublicKeyParameters(publicKeyBytes, PayloadOffset);
        signer.Init(forSigning: false, key);
        signer.BlockUpdate(fileSignatureBytes, PayloadOffset, SignatureLength);
        var commentBytes = Encoding.UTF8.GetBytes(expectedFileName);
        signer.BlockUpdate(commentBytes, 0, commentBytes.Length);
        if (!signer.VerifySignature(commentSignatureBytes))
            return false;

        var hash = await HashFileAsync(file, ct);
        signer.BlockUpdate(hash, 0, hash.Length);
        return signer.VerifySignature(fileSignatureBytes[PayloadOffset..]);
    }

    private static bool Decode(string? encoded, byte[] destination)
        => encoded is not null
           && Convert.TryFromBase64String(encoded, destination, out var length)
           && length == destination.Length;

    private static async Task<byte[]> HashFileAsync(Stream file, CancellationToken ct)
    {
        var digest = new Blake2bDigest();
        var buffer = new byte[65536];
        int length;
        while ((length = await file.ReadAsync(buffer, ct)) > 0)
        {
            digest.BlockUpdate(buffer, 0, length);
        }

        var hash = new byte[digest.GetDigestSize()];
        digest.DoFinal(hash, 0);
        return hash;
    }
}
