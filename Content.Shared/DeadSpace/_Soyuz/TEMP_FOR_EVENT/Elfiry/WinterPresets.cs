// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
namespace Content.Shared.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;

public enum WinterExample : byte { None, Snowman, Fox = 3, Unathi, Elf }

internal static class WinterPresets
{
    public static uint[] Make(WinterExample example, int side)
    {
        const uint snow = 0xEEF6FE, coal = 0x263449, carrot = 0xEA9041, red = 0xB63642;
        const uint teal = 0x337984;
        var data = new uint[side * side * side];

        void Oval(float x, float y, float z, float w, float d, float h, uint color)
        {
            for (var k = Math.Max(0, (int) (z - h)); k <= z + h && k < side; k++)
            for (var j = Math.Max(0, (int) (side / 2 + y - d)); j <= side / 2 + y + d && j < side; j++)
            for (var i = Math.Max(0, (int) (side / 2 + x - w)); i <= side / 2 + x + w && i < side; i++)
            {
                var dx = (i - side / 2 - x) / w;
                var dy = (j - side / 2 - y) / d;
                var dz = (k - z) / h;
                if (dx * dx + dy * dy + dz * dz <= 1)
                    data[i + side * (j + side * k)] = color + 1;
            }
        }

        const uint lime = 0x67CC40, belly = 0xB5EE85, leaf = 0x56B037;
        const uint wool = 0x3B648B, hem = 0x72BBDA, skin = 0xFFEACC, hair = 0xD2D7DC;
        const uint silver = 0xA8B5C9, green = 0x3C9137, marble = 0x88939D;
        switch (example)
        {
            case WinterExample.Unathi:
                // PlushieLizard: seated, upturned tail, big glass eyes and a little tongue.
                for (var k = 0; k < 10; k++)
                {
                    var r = 3.2f - k * 0.24f;
                    Oval(-k * 0.65f, -1 - k * 0.87f, 3 + k * k * 0.064f, r, r, r, leaf);
                }
                Oval(0, -1, 6, 4.8f, 4.2f, 5.7f, lime);
                Oval(0, 2, 6, 3.5f, 2.3f, 4.4f, belly);
                Oval(0, 0, 15, 6, 5.5f, 5.8f, lime);
                Oval(0, 4, 13, 5.5f, 5.5f, 3.3f, lime);
                foreach (var sign in new[] { -1, 1 })
                {
                    Oval(sign * 4, 2, 2, 2, 3.4f, 2.4f, lime);
                    Oval(sign * 4, 4, 2, 1.8f, 1.8f, 2.3f, leaf);
                    Oval(sign * 4, 1, 8, 1.7f, 2, 2.5f, lime);
                    Oval(sign * 4, 3, 7, 1.6f, 1.8f, 1.8f, lime);
                    Oval(sign * 4, 3, 17, 2.3f, 2.4f, 2.6f, 0x10151C);
                    Oval(sign * 4, 5, 18, 0.85f, 1, 0.85f, 0xFFFFFF);
                }
                Oval(0, 8, 10, 1, 1, 1.4f, 0xFF3D3D);
                Oval(0, 9, 9, 0.8f, 1, 1.4f, 0xFF2020);
                break;
            case WinterExample.Elf:
                // Eliria: high silver ponytail, long ears, green eyes and the CMO's winter coat.
                Oval(0, -3, 12, 4.5f, 1.8f, 6.5f, silver);
                Oval(0, -1, 16, 5, 4.4f, 5.8f, hair);
                Oval(0, 1, 16, 4.3f, 3.9f, 4.7f, skin);
                Oval(0, -4, 20, 2.5f, 2, 2, wool);
                for (var k = 0; k < 14; k++)
                {
                    var r = 2.3f - k * 0.08f;
                    Oval(1 + 0.36f * k, -5 - 2 * MathF.Sin(k * 0.24f), 21 - k, r, r, r, hair);
                }
                Oval(0, 0, 20, 4.8f, 4.3f, 2.5f, hair);
                Oval(-2, 3, 19, 2.4f, 1.6f, 1.6f, hair);
                Oval(2, 3, 19, 2, 1.5f, 1, hair);
                Oval(0, -2, 7, 4, 2, 5.6f, wool);
                for (var z = 3; z < 12; z++)
                {
                    var r = 4.2f - (z - 3) * 0.15f;
                    Oval(0, 0, z, r, 2.6f, 0.8f, z == 4 ? hem : snow);
                    Oval(0, 2, z, 1.2f, 1, 0.8f, wool);
                }
                foreach (var sign in new[] { -1, 1 })
                {
                    Oval(sign * 2, 1, 1, 1.4f, 2.3f, 2.2f, wool);
                    Oval(sign * 4, 2, 15, 1, 1, 4.4f, hair);
                    for (var k = 0; k < 5; k++)
                        Oval(sign * (4 + k), 0, 16 + k * 0.75f, 1.2f, 1, 2 - k * 0.3f, skin);
                    Oval(sign * 2, 4, 16, 0.85f, 0.9f, 1, green);
                    Oval(sign * 2, 4, 17, 0.85f, 0.85f, 0.85f, 0x344351);
                    Oval(sign * 4, 0, 9, 1.6f, 1.8f, 2.9f, snow);
                    Oval(sign * 4, 1, 7, 1.5f, 1.5f, 1, hem);
                    Oval(sign * 4, 1, 6, 1.2f, 1.2f, 1, wool);
                }
                Oval(0, 4, 14, 0.8f, 0.9f, 0.9f, 0xC27873);
                Oval(0, 0, 12, 4, 3.3f, 1.2f, hem);
                Oval(0, 3, 11, 1, 1, 1.2f, 0xE9BC57);
                // Pocket notebook.
                Oval(-3, 3, 7, 1.5f, 0.9f, 2, 0x345169);
                Oval(-3, 4, 8, 1, 0.8f, 0.8f, 0xF5D98E);
                break;
            case WinterExample.Fox:
                // PlushieMarbleFox: silver saddle, dark socks and a white-tipped brush.
                for (var k = 0; k <= 18; k++)
                {
                    var a = k * 0.21f;
                    var r = 1.7f + 1.3f * MathF.Sin(a * 0.88f);
                    Oval(-4 + 3.6f * MathF.Cos(a), -4 - 4.7f * MathF.Sin(a), r - 0.5f,
                        r, r, r, k > 11 ? snow : k > 7 ? marble : coal);
                }
                Oval(0, -1, 5, 3.5f, 5.4f, 3.5f, snow);
                Oval(0, -2, 7, 3, 4, 1.8f, marble);
                Oval(0, 3, 7, 3.6f, 3.3f, 4.6f, snow);
                Oval(0, 3, 11, 5.3f, 3.8f, 4, snow);
                foreach (var sign in new[] { -1, 1 })
                {
                    foreach (var y in new[] { -3, 4 })
                    {
                        Oval(sign * 2, y, 3, 1.4f, 1.7f, 3, snow);
                        Oval(sign * 2, y + 1, 1, 1.2f, 1.9f, 1.4f, coal);
                    }
                    Oval(sign * 3, 5, 11, 1.6f, 1.3f, 1.9f, marble);
                    Oval(sign * 2, 6, 12, 0.9f, 1, 0.9f, 0x18202B);
                    for (var k = 0; k < 6; k++)
                    {
                        var r = 2.5f - k * 0.33f;
                        Oval(sign * (3 + k * 0.35f), 2, 14 + k, r, 1.6f, 0.85f, coal);
                        if (k < 5)
                            Oval(sign * (3 + k * 0.35f), 3, 14 + k, r * 0.75f, 1, 1, silver);
                    }
                }
                Oval(0, 6, 10, 2, 2, 1.4f, snow);
                Oval(0, 8, 10, 0.85f, 1, 0.8f, coal);
                break;
            case WinterExample.Snowman:
                Oval(0, 0, 4, 6, 6, 5, snow);
                Oval(0, 0, 9, 4.8f, 4.8f, 4.5f, snow);
                Oval(0, 0, 14, 4, 4, 4, snow);
                Oval(0, 0, 11.5f, 5, 5, 1.2f, red);
                Oval(-2, 4, 9, 1.3f, 1.1f, 3.5f, red);
                Oval(0, 0, 16, 5, 5, 0.8f, coal);
                Oval(0, 0, 18, 3.5f, 3.5f, 2.5f, coal);
                Oval(0, 0, 17, 3.6f, 3.6f, 0.7f, teal);
                Oval(0, 5, 13, 0.9f, 2.5f, 0.9f, carrot);
                Oval(0, 5, 9, 0.9f, 1, 0.9f, coal);
                Oval(0, 6, 5, 0.9f, 1, 0.9f, coal);
                foreach (var sign in new[] { -1, 1 })
                    Oval(sign * 2, 4, 14, 0.8f, 0.8f, 0.8f, coal);
                break;
        }
        return data;
    }
}
