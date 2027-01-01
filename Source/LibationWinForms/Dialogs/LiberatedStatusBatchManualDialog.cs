using DataLayer;
using System;
using System.Windows.Forms;

namespace LibationWinForms.Dialogs;

public partial class LiberatedStatusBatchManualDialog : Form
{
	public LiberatedStatus BookLiberatedStatus { get; private set; }

	public class liberatedComboBoxItem
	{
		public LiberatedStatus Status { get; set; }
		public string? Text { get; set; }
		public override string? ToString() => Text;
	}

	public LiberatedStatusBatchManualDialog(bool isPdf, bool isBookmarks = false) : this()
	{
		if (isPdf)
			this.Text = this.Text.Replace("book", "PDF");
		else if (isBookmarks)
		{
			this.Text = "Liberated status: Whether the bookmarks have been downloaded";
			this.bookLiberatedLbl.Text = "Bookmarks";
			this.bookLiberatedCb.Left = this.bookLiberatedLbl.Right + 6;
		}
	}

	public LiberatedStatusBatchManualDialog()
	{
		InitializeComponent();
		this.SetLibationIcon();

		this.bookLiberatedCb.Items.Add(new liberatedComboBoxItem { Status = LiberatedStatus.Liberated, Text = "Downloaded" });
		this.bookLiberatedCb.Items.Add(new liberatedComboBoxItem { Status = LiberatedStatus.NotLiberated, Text = "Download Pending" });

		this.bookLiberatedCb.SelectedIndex = 0;
	}

	private void saveBtn_Click(object sender, EventArgs e)
	{
		if (bookLiberatedCb.SelectedItem is liberatedComboBoxItem item)
			BookLiberatedStatus = item.Status;
		this.DialogResult = DialogResult.OK;
	}
}
