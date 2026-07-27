// See https://aka.ms/new-console-template for more information

using System.Text;
using LZ4;

Directory.CreateDirectory("Decompressed");

const bool SPLIT = false;

foreach (var file in new DirectoryInfo("Shader").GetFiles("*.asset"))
{
    var txt = string.Join('\n',
        File.ReadAllText(file.FullName).Replace("%TAG !u! tag:unity3d.com,2011:", "").Split('\n')[3..]);
    var deserializer = new YamlDotNet.Serialization.Deserializer();
    var yaml = deserializer.Deserialize<dynamic>(txt);

    if (yaml["Shader"]["compressedBlob"] is not string shaderString)
    {
        Console.WriteLine("Shader data not found.");
        return;
    }

    Console.WriteLine($"Shader string is {shaderString}");

    byte[] shader = new byte[shaderString.Length / 2];

    for (int i = 0; i < shader.Length; i++)
    {
        string byteString = shaderString.Substring(i * 2, 2);
        shader[i] = Convert.ToByte(byteString, 16);
    }


    if (yaml["Shader"]["compressedLengths"] is not List<object> compressedLengths_)
    {
        Console.WriteLine("Compressed lengths not found.");
        return;
    }

    uint[] compressedLengths = new uint[compressedLengths_.Count];
    for (int i = 0; i < compressedLengths_.Count; i++)
    {
        var hex = (string)compressedLengths_[i];
        byte[] bytes = Enumerable.Range(0, hex.Length / 2)
            .Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16))
            .ToArray();
        uint value = BitConverter.ToUInt32(bytes, 0);
        compressedLengths[i] = value;
    }

    if (yaml["Shader"]["decompressedLengths"] is not List<object> decompressedLengths_)
    {
        Console.WriteLine("Decompressed lengths not found.");
        return;
    }

    uint[] decompressedLengths = new uint[decompressedLengths_.Count];
    for (int i = 0; i < decompressedLengths_.Count; i++)
    {
        var hex = (string)decompressedLengths_[i];
        byte[] bytes = Enumerable.Range(0, hex.Length / 2)
            .Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16))
            .ToArray();
        uint value = BitConverter.ToUInt32(bytes, 0);
        decompressedLengths[i] = value;
    }

    if (yaml["Shader"]["offsets"] is not List<object> offsets_)
    {
        Console.WriteLine("Offsets not found.");
        return;
    }

    uint[] offsets = new uint[offsets_.Count];
    for (int i = 0; i < offsets_.Count; i++)
    {
        var hex = (string)offsets_[i];
        byte[] bytes = Enumerable.Range(0, hex.Length / 2)
            .Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16))
            .ToArray();
        uint value = BitConverter.ToUInt32(bytes, 0);
        offsets[i] = value;
    }

//  unpack the shader data
    byte[] DecompressBlob(byte[] compressedBlob, uint offset, uint compressedLength, uint decompressedLength)
    {
        var result = new byte[decompressedLength];
        int bytesWritten = LZ4Codec.Decode(compressedBlob, (int)offset, (int)compressedLength, result, 0,
            (int)decompressedLength);
        if (bytesWritten != decompressedLength)
        {
            throw new Exception($"Read {bytesWritten}, which was less than expected {decompressedLength}");
        }

        return result;
    }

// the index 0 is glsl
    var offset = offsets[0];
    var compressedLength = compressedLengths[0];
    var decompressedLength = decompressedLengths[0];

    Console.WriteLine($"Compressed length: {compressedLength}, decompressed length: {decompressedLength}");
    Console.WriteLine($"Offset: {offset}");

    byte[] decompressedShader = DecompressBlob(shader, offset, compressedLength, decompressedLength);

// make the byte string
    string decompressedShaderString = Encoding.UTF8.GetString(decompressedShader);
    File.WriteAllText($"Decompressed/decompressed_{file.Name[..^6]}.glsl", decompressedShaderString);
    if (!SPLIT)
    {
        Console.WriteLine("Skipping Splitting");
        continue;
    }
    string[] splitted = decompressedShaderString.Split("PIXELSNAP_ON")[0].Split('\n');

    var depth = 0;
    var cache = "";
    var vertexShader = false;
    var fragmentShader = false;
    var writeIgnore = false;

    var vertCount = 0;
    var fragCount = 0;

    foreach (var s in splitted)
    {
        if (s.Contains("#ifdef VERTEX"))
        {
            vertexShader = true;
            Console.WriteLine("Vertex shader detected.");
            writeIgnore = true;
        }

        if (s.Contains("#ifdef FRAGMENT"))
        {
            fragmentShader = true;
            Console.WriteLine("Fragment shader detected.");
            writeIgnore = true;
        }

        if (s.Contains("#if"))
        {
            depth++;
        }
        else if (s.Contains("#endif"))
        {
            depth--;
        }




        if (depth == 0 && vertexShader)
        {
            Console.WriteLine("Vertex shader found, writing to file...");
            File.WriteAllText($"Decompressed/{file.Name[..^6]}{vertCount++}.vert", cache);
            cache = "";
            vertexShader = false;
        }

        if (depth == 0 && fragmentShader)
        {
            Console.WriteLine("Fragment shader found, writing to file...");
            File.WriteAllText($"Decompressed/{file.Name[..^6]}{vertCount++}.frag", cache);
            cache = "";
            fragmentShader = false;
        }

        if ((vertexShader || fragmentShader) && !writeIgnore)
        {
            cache += s + "\n";
        }

        writeIgnore = false;
    }

    Console.WriteLine("Shader decompressed successfully.");

}