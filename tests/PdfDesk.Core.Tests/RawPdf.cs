using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PdfDesk.Core.Tests;

/// <summary>
/// Writes small PDFs from hand-written objects, for test fixtures. Optionally encrypts them with the
/// standard security handler, AES-256 (V5 R6, ISO 32000-2 §7.6.4). Encryption covers streams only:
/// fixtures that are encrypted must not use strings outside the /Encrypt dictionary.
/// </summary>
internal sealed class RawPdf
{
    private readonly List<byte[]?> _objects = [];
    private readonly Dictionary<int, (string Dictionary, byte[] Data)> _streams = [];

    /// <summary>Document information dictionary, written unencrypted (do not combine with a password).</summary>
    public string? Info { get; set; }

    /// <summary>Reserves an object number, to be filled with <see cref="Set"/> (for forward references).</summary>
    public int Reserve()
    {
        _objects.Add(null);
        return _objects.Count;
    }

    public int Add(string dictionary)
    {
        var number = Reserve();
        Set(number, dictionary);
        return number;
    }

    public int AddStream(string dictionary, string content)
    {
        var number = Reserve();
        SetStream(number, dictionary, content);
        return number;
    }

    public void Set(int number, string dictionary) => _objects[number - 1] = Encoding.Latin1.GetBytes(dictionary);

    public void SetStream(int number, string dictionary, string content)
    {
        _streams[number] = (dictionary, Encoding.Latin1.GetBytes(content));
        _objects[number - 1] = [];
    }

    public void Save(string path, int root, string? userPassword = null)
    {
        var id = RandomNumberGenerator.GetBytes(16);
        byte[]? fileKey = null;
        int? encrypt = null;
        if (userPassword is not null)
        {
            fileKey = RandomNumberGenerator.GetBytes(32);
            encrypt = Add(EncryptDictionary(fileKey, userPassword, userPassword + "-owner"));
        }

        var info = Info is null ? (int?)null : Add(Info);
        using var output = new MemoryStream();
        void Write(string text) => output.Write(Encoding.Latin1.GetBytes(text));
        Write("%PDF-1.7\n%âãÏÓ\n");
        var offsets = new long[_objects.Count];
        for (var i = 0; i < _objects.Count; i++)
        {
            var number = i + 1;
            offsets[i] = output.Position;
            Write($"{number} 0 obj\n");
            if (_streams.TryGetValue(number, out var stream))
            {
                var data = fileKey is null ? stream.Data : EncryptAes(fileKey, stream.Data);
                Write($"<<{stream.Dictionary[2..^2]} /Length {data.Length}>>\nstream\n");
                output.Write(data);
                Write("\nendstream");
            }
            else
            {
                output.Write(_objects[i] ?? throw new InvalidOperationException($"Object {number} was reserved but not set."));
            }

            Write("\nendobj\n");
        }

        var xref = output.Position;
        Write($"xref\n0 {_objects.Count + 1}\n0000000000 65535 f\r\n");
        foreach (var offset in offsets)
        {
            Write(string.Create(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n\r\n"));
        }

        var hexId = Convert.ToHexString(id);
        Write($"trailer\n<</Size {_objects.Count + 1} /Root {root} 0 R /ID [<{hexId}><{hexId}>]");
        Write(info is null ? "" : $" /Info {info} 0 R");
        Write(encrypt is null ? ">>\n" : $" /Encrypt {encrypt} 0 R>>\n");
        Write($"startxref\n{xref}\n%%EOF\n");
        File.WriteAllBytes(path, output.ToArray());
    }

    private static string EncryptDictionary(byte[] fileKey, string userPassword, string ownerPassword)
    {
        var user = Encoding.UTF8.GetBytes(userPassword);
        var owner = Encoding.UTF8.GetBytes(ownerPassword);
        var (uValidation, uKey) = (RandomNumberGenerator.GetBytes(8), RandomNumberGenerator.GetBytes(8));
        byte[] u = [.. Hash(user, uValidation, []), .. uValidation, .. uKey];
        var ue = AesNoPadding(Hash(user, uKey, []), fileKey, CipherMode.CBC);
        var (oValidation, oKey) = (RandomNumberGenerator.GetBytes(8), RandomNumberGenerator.GetBytes(8));
        byte[] o = [.. Hash(owner, oValidation, u), .. oValidation, .. oKey];
        var oe = AesNoPadding(Hash(owner, oKey, u), fileKey, CipherMode.CBC);

        const int permissions = -4; // everything allowed
        var perms = new byte[16];
        BinaryPrimitives.WriteInt32LittleEndian(perms, permissions);
        perms[4] = perms[5] = perms[6] = perms[7] = 0xFF;
        "Tadb"u8.CopyTo(perms.AsSpan(8));
        RandomNumberGenerator.Fill(perms.AsSpan(12));
        perms = AesNoPadding(fileKey, perms, CipherMode.ECB);

        static string Hex(byte[] b) => "<" + Convert.ToHexString(b) + ">";
        return "<</Filter /Standard /V 5 /R 6 /Length 256 "
            + "/CF <</StdCF <</AuthEvent /DocOpen /CFM /AESV3 /Length 32>>>> /StmF /StdCF /StrF /StdCF "
            + $"/O {Hex(o)} /U {Hex(u)} /OE {Hex(oe)} /UE {Hex(ue)} /P {permissions} /Perms {Hex(perms)}>>";
    }

    /// <summary>Algorithm 2.B (R6 password hash).</summary>
    private static byte[] Hash(byte[] password, byte[] salt, byte[] userKey)
    {
        var k = SHA256.HashData([.. password, .. salt, .. userKey]);
        for (var round = 1; ; round++)
        {
            byte[] block = [.. password, .. k, .. userKey];
            var k1 = new byte[block.Length * 64];
            for (var i = 0; i < 64; i++)
            {
                block.CopyTo(k1, i * block.Length);
            }

            using var aes = Aes.Create();
            aes.Key = k[..16];
            var e = aes.EncryptCbc(k1, k[16..32], PaddingMode.None);
            k = (e[..16].Sum(b => b) % 3) switch
            {
                0 => SHA256.HashData(e),
                1 => SHA384.HashData(e),
                _ => SHA512.HashData(e),
            };

            if (round >= 64 && e[^1] <= round - 32)
            {
                return k[..32];
            }
        }
    }

    private static byte[] AesNoPadding(byte[] key, byte[] data, CipherMode mode)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        return mode == CipherMode.ECB
            ? aes.EncryptEcb(data, PaddingMode.None)
            : aes.EncryptCbc(data, new byte[16], PaddingMode.None);
    }

    /// <summary>Stream data: random IV followed by AES-256-CBC with PKCS#7 padding.</summary>
    private static byte[] EncryptAes(byte[] key, byte[] data)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        var iv = RandomNumberGenerator.GetBytes(16);
        return [.. iv, .. aes.EncryptCbc(data, iv, PaddingMode.PKCS7)];
    }
}
