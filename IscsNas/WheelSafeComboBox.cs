using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace IscsNas
{
	public class WheelSafeComboBox : ComboBox
	{
		private sealed class ChildWheelGuard : NativeWindow
		{
			private readonly WheelSafeComboBox owner;

			internal ChildWheelGuard(WheelSafeComboBox combo)
			{
				owner = combo;
			}

			internal void Attach(IntPtr handle)
			{
				if (!(base.Handle == handle))
				{
					Detach();
					if (handle != IntPtr.Zero)
					{
						AssignHandle(handle);
					}
				}
			}

			internal void Detach()
			{
				if (base.Handle != IntPtr.Zero)
				{
					ReleaseHandle();
				}
			}

			protected override void WndProc(ref Message m)
			{
				if (IsWheel(m.Msg))
				{
					owner.HandleWheel(ref m);
				}
				else
				{
					base.WndProc(ref m);
				}
			}
		}

		private struct NativeRect
		{
			internal int Left;

			internal int Top;

			internal int Right;

			internal int Bottom;
		}

		private struct ComboInfo
		{
			internal int Size;

			internal NativeRect ItemRect;

			internal NativeRect ButtonRect;

			internal int State;

			internal IntPtr Combo;

			internal IntPtr Item;

			internal IntPtr List;
		}

		private const int WmMouseWheel = 522;

		private const int WmMouseHorizontalWheel = 526;

		private readonly ChildWheelGuard editGuard;

		private readonly ChildWheelGuard listGuard;

		public WheelSafeComboBox()
		{
			editGuard = new ChildWheelGuard(this);
			listGuard = new ChildWheelGuard(this);
		}

		protected override void OnHandleCreated(EventArgs e)
		{
			base.OnHandleCreated(e);
			AttachWheelGuards();
		}

		protected override void OnDropDown(EventArgs e)
		{
			AttachWheelGuards();
			base.OnDropDown(e);
		}

		protected override void OnHandleDestroyed(EventArgs e)
		{
			editGuard.Detach();
			listGuard.Detach();
			base.OnHandleDestroyed(e);
		}

		protected override void WndProc(ref Message m)
		{
			if (IsWheel(m.Msg))
			{
				HandleWheel(ref m);
			}
			else
			{
				base.WndProc(ref m);
			}
		}

		protected override void OnMouseWheel(MouseEventArgs e)
		{
			HandledMouseEventArgs e2 = e as HandledMouseEventArgs;
			if (e2 != null)
			{
				e2.Handled = true;
			}
		}

		private static bool IsWheel(int message)
		{
			if (message != 522)
			{
				return message == 526;
			}
			return true;
		}

		private void HandleWheel(ref Message m)
		{
			m.Result = IntPtr.Zero;
			if (base.DroppedDown)
			{
				return;
			}
			for (Control control = base.Parent; control != null; control = control.Parent)
			{
				ScrollableControl scrollableControl = control as ScrollableControl;
				if (scrollableControl == null || !scrollableControl.AutoScroll || !scrollableControl.IsHandleCreated)
				{
					continue;
				}
				bool visible;
				if (m.Msg != 526)
				{
					if (scrollableControl.VerticalScroll.Visible)
					{
						goto IL_0070;
					}
					visible = scrollableControl.HorizontalScroll.Visible;
				}
				else
				{
					visible = scrollableControl.HorizontalScroll.Visible;
				}
				if (!visible)
				{
					continue;
				}
				goto IL_0070;
				IL_0070:
				m.Result = SendMessage(scrollableControl.Handle, m.Msg, m.WParam, m.LParam);
				break;
			}
		}

		private void AttachWheelGuards()
		{
			if (base.IsHandleCreated)
			{
				ComboInfo info = new ComboInfo
				{
					Size = Marshal.SizeOf(typeof(ComboInfo))
				};
				if (GetComboBoxInfo(base.Handle, ref info))
				{
					editGuard.Attach((info.Item == base.Handle) ? IntPtr.Zero : info.Item);
					listGuard.Attach((info.List == base.Handle) ? IntPtr.Zero : info.List);
				}
			}
		}

		[DllImport("user32.dll")]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool GetComboBoxInfo(IntPtr combo, ref ComboInfo info);

		[DllImport("user32.dll")]
		private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
	}
}
