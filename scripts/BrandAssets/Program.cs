using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
var root = Path.GetFullPath(args[0]);
using var source = Image.FromFile(Path.Combine(root, "assets/brand/racktide.png"));
var sizes = new[] {16,20,24,32,40,48,64,96,128,256};
var frames = new List<byte[]>();
foreach (var size in sizes) {
 using var bitmap = new Bitmap(size,size,PixelFormat.Format32bppArgb);
 using (var graphics=Graphics.FromImage(bitmap)) { graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;graphics.PixelOffsetMode=PixelOffsetMode.HighQuality;var scale=Math.Min((float)size/source.Width,(float)size/source.Height);var width=source.Width*scale;var height=source.Height*scale;graphics.DrawImage(source,(size-width)/2,(size-height)/2,width,height); }
 using var stream=new MemoryStream();bitmap.Save(stream,ImageFormat.Png);frames.Add(stream.ToArray());
}
var icon=Path.Combine(root,"assets/brand/racktide.ico");
using(var writer=new BinaryWriter(File.Create(icon))) {writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)sizes.Length);var offset=6+16*sizes.Length;for(var i=0;i<sizes.Length;i++){writer.Write((byte)(sizes[i]==256?0:sizes[i]));writer.Write((byte)(sizes[i]==256?0:sizes[i]));writer.Write((byte)0);writer.Write((byte)0);writer.Write((ushort)1);writer.Write((ushort)32);writer.Write(frames[i].Length);writer.Write(offset);offset+=frames[i].Length;}foreach(var frame in frames)writer.Write(frame);}
File.Copy(icon,Path.Combine(root,"src/Console/Web/favicon.ico"),true);
File.Copy(Path.Combine(root,"assets/brand/racktide.png"),Path.Combine(root,"src/Console/Web/brand.png"),true);
Console.WriteLine("Exported 10 icon sizes and copied web branding assets.");
