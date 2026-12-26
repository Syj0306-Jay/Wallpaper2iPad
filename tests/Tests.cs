using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Wallpaper;

internal static class Tests {
    static void Check(bool result, string name) {
        if (!result) throw new Exception("Failed: " + name);
    }

    static void Blocks() {
        byte[] red = {0, 248, 0, 0, 0, 0, 0, 0};
        const int opaqueRed = unchecked((int)0xffff0000);
        Check(Codec.Pixels(red, 4, 4, 7).All(p => p == opaqueRed), "DXT1");
        var dxt3 = Enumerable.Repeat((byte)255, 8).Concat(red).ToArray();
        Check(Codec.Pixels(dxt3, 3, 2, 6).All(p => p == opaqueRed), "DXT3");
        var dxt5 = new byte[]{128, 0, 0, 0, 0, 0, 0, 0}.Concat(red).ToArray();
        Check(Codec.Pixels(dxt5, 2, 2, 4).All(p => p == unchecked((int)0x80ff0000)), "DXT5");
        var packed = new byte[]{0x13, 65, 1, 0, 0x50, 66, 67, 68, 69, 70};
        Check(Encoding.ASCII.GetString(Codec.Unpack(packed, 13)) == "AAAAAAAABCDEF", "LZ4");
        Console.WriteLine("DXT1/3/5 and LZ4 passed");
    }

    // Four RGBA pixels. No Workshop files or downloads are used.
    static byte[] Texture() {
        using (var ms = new MemoryStream())
        using (var w = new BinaryWriter(ms)) {
            w.Write(Encoding.ASCII.GetBytes("TEXV0005\0TEXI0001\0"));
            foreach (int v in new[]{0, 0, 2, 2, 2, 2, 0}) w.Write(v);
            w.Write(Encoding.ASCII.GetBytes("TEXB0003\0"));
            foreach (int v in new[]{1, -1, 1, 2, 2, 0, 0, 16}) w.Write(v);
            w.Write(new byte[]{255,0,0,255, 0,255,0,255, 0,0,255,255, 255,255,255,255});
            return ms.ToArray();
        }
    }

    static void WriteText(BinaryWriter w, string text) {
        byte[] data = Encoding.UTF8.GetBytes(text);
        w.Write(data.Length);
        w.Write(data);
    }

    static void Fixture(string dir) {
        string[] names = {"scene.json", "models/test.json", "materials/test.json", "materials/test.tex"};
        byte[][] files = {
            Encoding.UTF8.GetBytes(@"{""objects"":[{""image"":""models/test.json"",""name"":""Test layer""}]}"),
            Encoding.UTF8.GetBytes(@"{""material"":""materials/test.json""}"),
            Encoding.UTF8.GetBytes(@"{""passes"":[{""textures"":[""test""]}]}"),
            Texture()
        };
        File.WriteAllText(Path.Combine(dir, "project.json"), @"{""type"":""scene"",""file"":""scene.json""}");
        using (var w = new BinaryWriter(File.Open(Path.Combine(dir, "scene.pkg"), FileMode.CreateNew))) {
            WriteText(w, "PKGV0012");
            w.Write(names.Length);
            int offset = 0;
            for (int i = 0; i < names.Length; i++) {
                WriteText(w, names[i]);
                w.Write(offset);
                w.Write(files[i].Length);
                offset += files[i].Length;
            }
            foreach (var data in files) w.Write(data);
        }
    }

    static void Run(string dir) {
        Fixture(dir);
        var app = new Application();
        var ed = new Editor();
        foreach (var name in new[]{"scene.pkg", "project.json", ""}) {
            var x = Editor.ReadFirst(Path.Combine(dir, name));
            Check(x.Item1.Items[x.Item2].Label == "Test layer", "scene reference");
            Check(x.Item3.PixelWidth == 2 && x.Item3.PixelHeight == 2, "source dimensions");
            var pixels = new int[4];
            x.Item3.CopyPixels(pixels, 8, 0);
            Check(pixels[0] == unchecked((int)0xffff0000) && pixels[2] == unchecked((int)0xff0000ff), "RGBA");
            ed.SetImage(x.Item1, x.Item2, x.Item3);
        }
        Console.WriteLine("PKG, JSON, folder and RGBA passed");
        int[] widths = {2420, 1668, 2420, 2, 1920, 1080};
        int[] heights = {1668, 2420, 2420, 2, 1080, 1920};
        for (int i = 0; i < widths.Length; i++) {
            ed.Preset(i);
            var output = ed.F.Make(ed.Image);
            Check(output.PixelWidth == widths[i] && output.PixelHeight == heights[i], "preset " + i);
            if (i == 2) Check(ed.UI<System.Windows.Shapes.Rectangle>("Guide").Visibility == Visibility.Visible, "guide");
        }
        ed.UI<TextBox>("WidthBox").Text = "320";
        ed.UI<TextBox>("HeightBox").Text = "180";
        ed.UI<RadioButton>("Fit2").IsChecked = true;
        foreach (string ext in new[]{"png", "jpg"}) {
            ed.UI<RadioButton>(ext == "png" ? "Png" : "Jpg").IsChecked = true;
            string path = Path.Combine(dir, "output." + ext);
            ed.F.Save(ed.Image, path, false);
            byte[] bytes = File.ReadAllBytes(path);
            Check(bytes[0] == (ext == "png" ? 0x89 : 0xff), "file type " + ext);
            var decoded = Codec.Standard(bytes);
            Check(decoded.PixelWidth == 320 && decoded.PixelHeight == 180, "saved dimensions");
        }
        ed.UI<TextBox>("WidthBox").Text = "0";
        Check(!ed.UI<Button>("Save").IsEnabled, "invalid width");
        Console.WriteLine("Presets, size validation and PNG/JPEG export passed");
    }

    [STAThread]
    public static int Main() {
        string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try {
            Blocks();
            Run(dir);
            return 0;
        } catch (Exception ex) {
            Console.Error.WriteLine(ex);
            return 1;
        } finally {
            foreach (string name in new[]{"scene.pkg", "project.json", "output.jpg", "output.png"})
                File.Delete(Path.Combine(dir, name));
            Directory.Delete(dir, false);
        }
    }
}
