using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace IscsNas
{
	internal static class OfficeIcons
	{
		private const string ResourcePrefix = "IscsNas.Lucide.";

		private static readonly object Sync = new object();

		private static readonly Dictionary<string, Bitmap> Images = new Dictionary<string, Bitmap>(StringComparer.Ordinal);

		private static string CanonicalName(string name)
		{
			if (string.IsNullOrEmpty(name) || name.Length > 64)
			{
				return null;
			}
			name = name.ToLowerInvariant();
			if (name == "circle-help")
			{
				name = "circle-question-mark";
			}
			if (name == "trash-2")
			{
				name = "trash";
			}
			foreach (char c in name)
			{
				if ((c < 'a' || c > 'z') && (c < '0' || c > '9') && c != '-')
				{
					return null;
				}
			}
			return name;
		}

		private static Bitmap Load(string name)
		{
			Bitmap value;
			if (Images.TryGetValue(name, out value))
			{
				return value;
			}
			value = null;
			try
			{
				using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("IscsNas.Lucide." + name + ".png"))
				{
					if (stream != null)
					{
						using (Image original = Image.FromStream(stream, true, true))
						{
							value = new Bitmap(original);
						}
					}
				}
			}
			catch (ArgumentException)
			{
			}
			catch (ExternalException)
			{
			}
			catch (OutOfMemoryException)
			{
			}
			Images[name] = value;
			return value;
		}

		internal static void Draw(Graphics graphics, string name, Rectangle bounds, Color color)
		{
			if (graphics == null || bounds.Width <= 0 || bounds.Height <= 0 || color.A == 0)
			{
				return;
			}
			name = CanonicalName(name);
			if (name == null)
			{
				return;
			}
			lock (Sync)
			{
				Bitmap bitmap = Load(name);
				if (bitmap == null)
				{
					return;
				}
				GraphicsState graphicsState = null;
				try
				{
					graphicsState = graphics.Save();
					graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
					graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
					using (ImageAttributes imageAttributes = new ImageAttributes())
					{
						float[][] array = new float[5][];
						float[] array2 = new float[5];
						array[0] = array2;
						float[] array3 = new float[5];
						array[1] = array3;
						float[] array4 = new float[5];
						array[2] = array4;
						array[3] = new float[5]
						{
							0f,
							0f,
							0f,
							(float)(int)color.A / 255f,
							0f
						};
						array[4] = new float[5]
						{
							(float)(int)color.R / 255f,
							(float)(int)color.G / 255f,
							(float)(int)color.B / 255f,
							0f,
							1f
						};
						ColorMatrix newColorMatrix = new ColorMatrix(array);
						imageAttributes.SetColorMatrix(newColorMatrix, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
						imageAttributes.SetWrapMode(WrapMode.TileFlipXY);
						graphics.DrawImage(bitmap, bounds, 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel, imageAttributes);
					}
				}
				catch (ArgumentException)
				{
				}
				catch (ExternalException)
				{
				}
				catch (ObjectDisposedException)
				{
				}
				finally
				{
					if (graphicsState != null)
					{
						try
						{
							graphics.Restore(graphicsState);
						}
						catch (ArgumentException)
						{
						}
						catch (ExternalException)
						{
						}
						catch (ObjectDisposedException)
						{
						}
					}
				}
			}
		}

		internal static void Clear()
		{
			lock (Sync)
			{
				foreach (Bitmap value in Images.Values)
				{
					if (value != null)
					{
						value.Dispose();
					}
				}
				Images.Clear();
			}
		}
	}
}
