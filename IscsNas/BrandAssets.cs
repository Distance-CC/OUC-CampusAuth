using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace IscsNas
{
	internal static class BrandAssets
	{
		internal static Icon LoadApplicationIcon()
		{
			using (Stream stream = typeof(BrandAssets).Assembly.GetManifestResourceStream("IscsNas.Branding.Application.ico"))
			{
				if (stream != null)
				{
					using (Icon icon = new Icon(stream))
					{
						return (Icon)icon.Clone();
					}
				}
			}
			using (Bitmap bitmap = LoadLabLogo())
			{
				using (Bitmap bitmap2 = new Bitmap(32, 32))
				{
					using (Graphics graphics = Graphics.FromImage(bitmap2))
					{
						graphics.Clear(Color.Transparent);
						graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
						graphics.SmoothingMode = SmoothingMode.AntiAlias;
						using (TextureBrush textureBrush = new TextureBrush(bitmap))
						{
							using (Matrix transform = new Matrix(32f / (float)bitmap.Width, 0f, 0f, 32f / (float)bitmap.Height, 0f, 0f))
							{
								textureBrush.Transform = transform;
								graphics.FillEllipse(textureBrush, new RectangleF(0f, 0f, 32f, 32f));
							}
						}
					}
					IntPtr hicon = bitmap2.GetHicon();
					try
					{
						using (Icon icon2 = Icon.FromHandle(hicon))
						{
							return (Icon)icon2.Clone();
						}
					}
					finally
					{
						DestroyIcon(hicon);
					}
				}
			}
		}

		[DllImport("user32.dll")]
		private static extern bool DestroyIcon(IntPtr handle);

		internal static Bitmap LoadLabLogo()
		{
			return LoadBitmap("IscsNas.Branding.LabLogo.png");
		}

		internal static Bitmap LoadUniversityLogo()
		{
			return LoadBitmap("IscsNas.Branding.UniversityLogo.png");
		}

		private static Bitmap LoadBitmap(string resourceName)
		{
			using (Stream stream = typeof(BrandAssets).Assembly.GetManifestResourceStream(resourceName))
			{
				if (stream == null)
				{
					throw new InvalidOperationException("缺少内置品牌图片资源：" + resourceName);
				}
				using (Bitmap bitmap = new Bitmap(stream))
				{
					return bitmap.Clone(new Rectangle(Point.Empty, bitmap.Size), PixelFormat.Format32bppArgb);
				}
			}
		}

		internal static Rectangle FindContentBounds(Bitmap image)
		{
			if (image == null)
			{
				throw new ArgumentNullException("image");
			}
			Rectangle rectangle = new Rectangle(Point.Empty, image.Size);
			Bitmap bitmap = null;
			Bitmap bitmap2 = image;
			BitmapData bitmapData = null;
			try
			{
				if (image.PixelFormat != PixelFormat.Format32bppArgb)
				{
					bitmap = image.Clone(rectangle, PixelFormat.Format32bppArgb);
					bitmap2 = bitmap;
				}
				bitmapData = bitmap2.LockBits(rectangle, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
				int width = bitmap2.Width;
				int height = bitmap2.Height;
				byte[] array = new byte[checked(width * 4)];
				int num = width;
				int num2 = height;
				int num3 = -1;
				int num4 = -1;
				for (int i = 0; i < height; i++)
				{
					Marshal.Copy(IntPtr.Add(bitmapData.Scan0, checked(i * bitmapData.Stride)), array, 0, array.Length);
					for (int j = 0; j < width; j++)
					{
						int num5 = j * 4;
						if (array[num5 + 3] > 16 && (array[num5] < 245 || array[num5 + 1] < 245 || array[num5 + 2] < 245))
						{
							if (j < num)
							{
								num = j;
							}
							if (j > num3)
							{
								num3 = j;
							}
							if (i < num2)
							{
								num2 = i;
							}
							if (i > num4)
							{
								num4 = i;
							}
						}
					}
				}
				if (num3 < num || num4 < num2)
				{
					return rectangle;
				}
				int num6 = Math.Max(1, (int)Math.Ceiling((double)(num3 - num + 1) * 0.02));
				int num7 = Math.Max(1, (int)Math.Ceiling((double)(num4 - num2 + 1) * 0.02));
				num = Math.Max(0, num - num6);
				num2 = Math.Max(0, num2 - num7);
				num3 = Math.Min(width - 1, num3 + num6);
				num4 = Math.Min(height - 1, num4 + num7);
				return Rectangle.FromLTRB(num, num2, num3 + 1, num4 + 1);
			}
			finally
			{
				if (bitmapData != null)
				{
					bitmap2.UnlockBits(bitmapData);
				}
				if (bitmap != null)
				{
					bitmap.Dispose();
				}
			}
		}
	}
}
