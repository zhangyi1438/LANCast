using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;

namespace LanCast.Core
{
    // Pure C# ISO/IEC 18004 QR Code encoder (Byte mode, Error Correction Level L, Versions 1..8, up to 192 UTF-8 bytes)
    // Zero external dependencies; renders crisp scannable QR bitmaps for mobile quick-connect.
    public static class QrCodeGenerator
    {
        // Version 1..8 EC Level L specs:
        // totalCodewords, ecCodewordsPerBlock, numBlocks, alignmentCenter (0 if none)
        private static readonly int[] DataCodewordsL = { 0, 19, 34, 55, 80, 108, 136, 156, 194 };
        private static readonly int[] EcPerBlockL =    { 0,  7, 10, 15, 20,  26,  18,  20,  24 };
        private static readonly int[] NumBlocksL =     { 0,  1,  1,  1,  1,   1,   2,   2,   2 };
        private static readonly int[][] AlignCoords =
        {
            new int[0],
            new int[0],
            new int[] { 6, 18 },
            new int[] { 6, 22 },
            new int[] { 6, 26 },
            new int[] { 6, 30 },
            new int[] { 6, 34 },
            new int[] { 6, 22, 38 },
            new int[] { 6, 24, 42 }
        };

        // Precomputed 15-bit format strings for EC Level L (01) and masks 0..7 (with BCH + XOR 0x5412)
        private static readonly int[] FormatBitsL =
        {
            0x77C4, 0x72F3, 0x7DAA, 0x789D, 0x662F, 0x6318, 0x6C41, 0x6976
        };

        // Precomputed 18-bit version info for versions 7..8
        private static readonly int[] VersionBits =
        {
            0, 0, 0, 0, 0, 0, 0, 0x07C94, 0x085BC
        };

        public static bool[,] Encode(string text)
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(text ?? "");
            int version = SelectVersion(utf8.Length);
            int size = version * 4 + 17;

            byte[] dataCw = BuildDataCodewords(utf8, DataCodewordsL[version]);
            byte[] fullCw = BuildInterleavedCodewords(dataCw, EcPerBlockL[version], NumBlocksL[version]);

            bool[,] modules = new bool[size, size];
            bool[,] isFunc = new bool[size, size];

            DrawFunctionPatterns(modules, isFunc, version, size);
            PlaceDataBits(modules, isFunc, size, fullCw);

            // Evaluate masks 0..7 and select lowest penalty
            int bestMask = 0;
            int bestPenalty = int.MaxValue;
            bool[,] bestMatrix = null;

            for (int mask = 0; mask < 8; mask++)
            {
                bool[,] cand = (bool[,])modules.Clone();
                ApplyMask(cand, isFunc, size, mask);
                DrawFormatBits(cand, size, FormatBitsL[mask]);
                if (version >= 7)
                {
                    DrawVersionBits(cand, size, VersionBits[version]);
                }
                int pen = ComputePenalty(cand, size);
                if (pen < bestPenalty)
                {
                    bestPenalty = pen;
                    bestMask = mask;
                    bestMatrix = cand;
                }
            }

            return bestMatrix;
        }

        public static Bitmap RenderBitmap(string text, int targetPixels)
        {
            bool[,] matrix = Encode(text);
            int n = matrix.GetLength(0);
            int quiet = 3;
            int totalModules = n + quiet * 2;
            int scale = Math.Max(2, targetPixels / totalModules);
            int imgSize = totalModules * scale;

            Bitmap bmp = new Bitmap(imgSize, imgSize);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                using (Brush black = new SolidBrush(Color.FromArgb(15, 23, 42)))
                {
                    for (int y = 0; y < n; y++)
                    {
                        for (int x = 0; x < n; x++)
                        {
                            if (matrix[y, x])
                            {
                                g.FillRectangle(black, (x + quiet) * scale, (y + quiet) * scale, scale, scale);
                            }
                        }
                    }
                }
            }
            return bmp;
        }

        private static int SelectVersion(int byteLen)
        {
            // Byte mode overhead: 4-bit mode + 8-bit length = 12 bits -> need byteLen + 2 <= dataCodewords
            for (int v = 1; v <= 8; v++)
            {
                if (byteLen + 2 <= DataCodewordsL[v]) return v;
            }
            throw new ArgumentException("QR 文本过长（超过 192 字节）");
        }

        private static byte[] BuildDataCodewords(byte[] data, int capacity)
        {
            List<bool> bits = new List<bool>(capacity * 8);
            AppendBits(bits, 0x4, 4);           // Byte mode indicator
            AppendBits(bits, data.Length, 8);   // Character count (versions 1..9 use 8 bits)
            for (int i = 0; i < data.Length; i++)
            {
                AppendBits(bits, data[i], 8);
            }

            int totalBits = capacity * 8;
            int term = Math.Min(4, totalBits - bits.Count);
            AppendBits(bits, 0, term);
            while (bits.Count % 8 != 0) bits.Add(false);

            byte[] result = new byte[capacity];
            int byteCount = bits.Count / 8;
            for (int i = 0; i < byteCount; i++)
            {
                int b = 0;
                for (int k = 0; k < 8; k++)
                {
                    b = (b << 1) | (bits[i * 8 + k] ? 1 : 0);
                }
                result[i] = (byte)b;
            }

            byte pad = 0xEC;
            for (int i = byteCount; i < capacity; i++)
            {
                result[i] = pad;
                pad = (pad == 0xEC) ? (byte)0x11 : (byte)0xEC;
            }
            return result;
        }

        private static void AppendBits(List<bool> bits, int val, int len)
        {
            for (int i = len - 1; i >= 0; i--)
            {
                bits.Add(((val >> i) & 1) != 0);
            }
        }

        private static byte[] BuildInterleavedCodewords(byte[] data, int ecLen, int numBlocks)
        {
            byte[] gen = BuildRsGenerator(ecLen);
            int shortBlockLen = data.Length / numBlocks;
            int numLongBlocks = data.Length % numBlocks;

            byte[][] dataBlocks = new byte[numBlocks][];
            byte[][] ecBlocks = new byte[numBlocks][];
            int offset = 0;
            for (int b = 0; b < numBlocks; b++)
            {
                int len = shortBlockLen + (b >= numBlocks - numLongBlocks ? 1 : 0);
                dataBlocks[b] = new byte[len];
                Buffer.BlockCopy(data, offset, dataBlocks[b], 0, len);
                offset += len;
                ecBlocks[b] = ComputeRsRemainder(dataBlocks[b], gen, ecLen);
            }

            List<byte> outBytes = new List<byte>(data.Length + numBlocks * ecLen);
            int maxDataLen = shortBlockLen + (numLongBlocks > 0 ? 1 : 0);
            for (int i = 0; i < maxDataLen; i++)
            {
                for (int b = 0; b < numBlocks; b++)
                {
                    if (i < dataBlocks[b].Length) outBytes.Add(dataBlocks[b][i]);
                }
            }
            for (int i = 0; i < ecLen; i++)
            {
                for (int b = 0; b < numBlocks; b++)
                {
                    outBytes.Add(ecBlocks[b][i]);
                }
            }
            return outBytes.ToArray();
        }

        private static byte[] BuildRsGenerator(int degree)
        {
            byte[] poly = new byte[degree];
            poly[degree - 1] = 1;
            byte root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++)
                {
                    poly[j] = GfMul(poly[j], root);
                    if (j + 1 < degree) poly[j] ^= poly[j + 1];
                }
                root = GfMul(root, 0x02);
            }
            return poly;
        }

        private static byte[] ComputeRsRemainder(byte[] data, byte[] gen, int degree)
        {
            byte[] rem = new byte[degree];
            for (int i = 0; i < data.Length; i++)
            {
                byte factor = (byte)(data[i] ^ rem[0]);
                Buffer.BlockCopy(rem, 1, rem, 0, degree - 1);
                rem[degree - 1] = 0;
                for (int j = 0; j < degree; j++)
                {
                    rem[j] ^= GfMul(gen[j], factor);
                }
            }
            return rem;
        }

        private static byte GfMul(byte x, byte y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--)
            {
                z = (z << 1) ^ ((z >> 7) * 0x11D);
                z ^= ((y >> i) & 1) * x;
            }
            return (byte)z;
        }

        private static void DrawFunctionPatterns(bool[,] m, bool[,] isFunc, int version, int size)
        {
            // Timing patterns
            for (int i = 0; i < size; i++)
            {
                SetFunc(m, isFunc, 6, i, i % 2 == 0);
                SetFunc(m, isFunc, i, 6, i % 2 == 0);
            }

            // Three finder patterns + separators
            DrawFinder(m, isFunc, 3, 3, size);
            DrawFinder(m, isFunc, size - 4, 3, size);
            DrawFinder(m, isFunc, 3, size - 4, size);

            // Alignment patterns
            int[] align = AlignCoords[version];
            for (int i = 0; i < align.Length; i++)
            {
                for (int j = 0; j < align.Length; j++)
                {
                    if ((i == 0 && j == 0) || (i == 0 && j == align.Length - 1) || (i == align.Length - 1 && j == 0))
                        continue;
                    DrawAlignment(m, isFunc, align[i], align[j]);
                }
            }

            // Reserve format info areas
            for (int i = 0; i <= 8; i++)
            {
                if (i != 6) { isFunc[8, i] = true; isFunc[i, 8] = true; }
            }
            for (int i = size - 8; i < size; i++)
            {
                isFunc[8, i] = true;
                isFunc[i, 8] = true;
            }
            SetFunc(m, isFunc, 8, size - 8, true); // Dark module

            // Reserve version info areas for version >= 7
            if (version >= 7)
            {
                for (int i = 0; i < 6; i++)
                {
                    for (int j = 0; j < 3; j++)
                    {
                        isFunc[i, size - 11 + j] = true;
                        isFunc[size - 11 + j, i] = true;
                    }
                }
            }
        }

        private static void DrawFinder(bool[,] m, bool[,] isFunc, int cx, int cy, int size)
        {
            for (int dy = -4; dy <= 4; dy++)
            {
                for (int dx = -4; dx <= 4; dx++)
                {
                    int x = cx + dx, y = cy + dy;
                    if (x < 0 || y < 0 || x >= size || y >= size) continue;
                    int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    SetFunc(m, isFunc, x, y, dist != 2 && dist != 4);
                }
            }
        }

        private static void DrawAlignment(bool[,] m, bool[,] isFunc, int cx, int cy)
        {
            for (int dy = -2; dy <= 2; dy++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    SetFunc(m, isFunc, cx + dx, cy + dy, dist != 1);
                }
            }
        }

        private static void SetFunc(bool[,] m, bool[,] isFunc, int x, int y, bool dark)
        {
            m[y, x] = dark;
            isFunc[y, x] = true;
        }

        private static void PlaceDataBits(bool[,] m, bool[,] isFunc, int size, byte[] data)
        {
            int bitIdx = 0;
            int totalBits = data.Length * 8;
            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < size; vert++)
                {
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        bool upward = ((right + 1) & 2) == 0;
                        int y = upward ? (size - 1 - vert) : vert;
                        if (!isFunc[y, x] && bitIdx < totalBits)
                        {
                            bool dark = ((data[bitIdx >> 3] >> (7 - (bitIdx & 7))) & 1) != 0;
                            m[y, x] = dark;
                            bitIdx++;
                        }
                    }
                }
            }
        }

        private static void ApplyMask(bool[,] m, bool[,] isFunc, int size, int mask)
        {
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (isFunc[y, x]) continue;
                    bool invert = false;
                    switch (mask)
                    {
                        case 0: invert = (x + y) % 2 == 0; break;
                        case 1: invert = y % 2 == 0; break;
                        case 2: invert = x % 3 == 0; break;
                        case 3: invert = (x + y) % 3 == 0; break;
                        case 4: invert = ((x / 3) + (y / 2)) % 2 == 0; break;
                        case 5: invert = ((x * y) % 2) + ((x * y) % 3) == 0; break;
                        case 6: invert = (((x * y) % 2) + ((x * y) % 3)) % 2 == 0; break;
                        case 7: invert = (((x + y) % 2) + ((x * y) % 3)) % 2 == 0; break;
                    }
                    if (invert) m[y, x] = !m[y, x];
                }
            }
        }

        private static void DrawFormatBits(bool[,] m, int size, int bits)
        {
            // First copy around top-left finder
            for (int i = 0; i <= 5; i++) m[i, 8] = ((bits >> i) & 1) != 0;
            m[7, 8] = ((bits >> 6) & 1) != 0;
            m[8, 8] = ((bits >> 7) & 1) != 0;
            m[8, 7] = ((bits >> 8) & 1) != 0;
            for (int i = 9; i < 15; i++) m[8, 14 - i] = ((bits >> i) & 1) != 0;

            // Second copy around top-right & bottom-left finders
            for (int i = 0; i < 8; i++) m[8, size - 1 - i] = ((bits >> i) & 1) != 0;
            for (int i = 8; i < 15; i++) m[size - 15 + i, 8] = ((bits >> i) & 1) != 0;
            m[size - 8, 8] = true;
        }

        private static void DrawVersionBits(bool[,] m, int size, int bits)
        {
            for (int i = 0; i < 18; i++)
            {
                bool dark = ((bits >> i) & 1) != 0;
                int a = size - 11 + (i % 3);
                int b = i / 3;
                m[b, a] = dark;
                m[a, b] = dark;
            }
        }

        private static int ComputePenalty(bool[,] m, int size)
        {
            int penalty = 0;
            // Horizontal & vertical runs
            for (int y = 0; y < size; y++)
            {
                int runH = 1, runV = 1;
                for (int x = 1; x < size; x++)
                {
                    if (m[y, x] == m[y, x - 1]) runH++;
                    else { if (runH >= 5) penalty += runH - 2; runH = 1; }

                    if (m[x, y] == m[x - 1, y]) runV++;
                    else { if (runV >= 5) penalty += runV - 2; runV = 1; }
                }
                if (runH >= 5) penalty += runH - 2;
                if (runV >= 5) penalty += runV - 2;
            }
            // 2x2 blocks
            for (int y = 0; y < size - 1; y++)
            {
                for (int x = 0; x < size - 1; x++)
                {
                    bool c = m[y, x];
                    if (c == m[y, x + 1] && c == m[y + 1, x] && c == m[y + 1, x + 1]) penalty += 3;
                }
            }
            return penalty;
        }
    }
}
