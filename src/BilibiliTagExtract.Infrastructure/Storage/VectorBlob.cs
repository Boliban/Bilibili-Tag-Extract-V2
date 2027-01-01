using System.Buffers.Binary;

namespace BilibiliTagExtract.Infrastructure.Storage;

public static class VectorBlob
{
    public static byte[] Serialize(float[] vector)
    {
        ArgumentNullException.ThrowIfNull(vector);
        byte[] bytes = new byte[vector.Length * sizeof(float)];
        for (int index = 0; index < vector.Length; index++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(index * sizeof(float), sizeof(float)), vector[index]);
        }

        return bytes;
    }

    public static float[] Deserialize(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length % sizeof(float) != 0)
        {
            throw new InvalidDataException("向量字节长度不是 float32 的整数倍。");
        }

        float[] vector = new float[bytes.Length / sizeof(float)];
        for (int index = 0; index < vector.Length; index++)
        {
            vector[index] = BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(index * sizeof(float), sizeof(float)));
        }

        return vector;
    }
}
