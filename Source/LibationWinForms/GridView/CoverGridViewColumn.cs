using System.Windows.Forms;

namespace LibationWinForms.GridView;

/// <summary>
/// An image column whose cells tell screen readers "Cover art" instead of the image's type name
/// (System.Drawing.Bitmap), which is what a plain <see cref="DataGridViewImageCell"/> reports.
/// </summary>
public class CoverGridViewColumn : DataGridViewImageColumn
{
	public CoverGridViewColumn()
	{
		CellTemplate = new CoverGridViewCell();
	}
}

internal class CoverGridViewCell : DataGridViewImageCell
{
	protected override AccessibleObject CreateAccessibilityInstance() => new CoverCellAccessibleObject(this);

	private class CoverCellAccessibleObject(DataGridViewCell owner) : DataGridViewImageCellAccessibleObject(owner)
	{
		public override string? Value
		{
			get => "Cover art";
			set { }
		}
	}
}
