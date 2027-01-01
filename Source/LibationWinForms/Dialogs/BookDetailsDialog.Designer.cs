namespace LibationWinForms.Dialogs
{
    partial class BookDetailsDialog
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

		#region Windows Form Designer generated code

		/// <summary>
		/// Required method for Designer support - do not modify
		/// the contents of this method with the code editor.
		/// </summary>
		private void InitializeComponent()
		{
			saveBtn = new System.Windows.Forms.Button();
			newTagsTb = new System.Windows.Forms.TextBox();
			tagsDescLbl = new System.Windows.Forms.Label();
			titleLbl = new System.Windows.Forms.Label();
			titleTb = new System.Windows.Forms.TextBox();
			descLbl = new System.Windows.Forms.Label();
			descriptionTb = new System.Windows.Forms.TextBox();
			coverPb = new System.Windows.Forms.PictureBox();
			detailsTb = new System.Windows.Forms.TextBox();
			tagsGb = new System.Windows.Forms.GroupBox();
			cancelBtn = new System.Windows.Forms.Button();
			liberatedGb = new System.Windows.Forms.GroupBox();
			pdfLiberatedCb = new System.Windows.Forms.ComboBox();
			pdfLiberatedLbl = new System.Windows.Forms.Label();
			bookLiberatedCb = new System.Windows.Forms.ComboBox();
			bookLiberatedLbl = new System.Windows.Forms.Label();
			liberatedDescLbl = new System.Windows.Forms.Label();
			audibleLink = new System.Windows.Forms.LinkLabel();
			dolbyAtmosPb = new System.Windows.Forms.PictureBox();
			((System.ComponentModel.ISupportInitialize)coverPb).BeginInit();
			tagsGb.SuspendLayout();
			liberatedGb.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)dolbyAtmosPb).BeginInit();
			SuspendLayout();
			// 
			// saveBtn
			// 
			saveBtn.Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right;
			saveBtn.Location = new System.Drawing.Point(376, 566);
			saveBtn.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
			saveBtn.Name = "saveBtn";
			saveBtn.Size = new System.Drawing.Size(88, 27);
			saveBtn.TabIndex = 6;
			saveBtn.Text = "Save";
			saveBtn.UseVisualStyleBackColor = true;
			saveBtn.Click += saveBtn_Click;
			// 
			// newTagsTb
			// 
			newTagsTb.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right;
			newTagsTb.Location = new System.Drawing.Point(7, 173);
			newTagsTb.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
			newTagsTb.Name = "newTagsTb";
			newTagsTb.ScrollBars = System.Windows.Forms.ScrollBars.Both;
			newTagsTb.Size = new System.Drawing.Size(556, 23);
			newTagsTb.TabIndex = 5;
			// 
			// tagsDescLbl
			// 
			tagsDescLbl.AutoSize = true;
			tagsDescLbl.Location = new System.Drawing.Point(7, 153);
			tagsDescLbl.Margin = new System.Windows.Forms.Padding(4, 0, 4, 0);
			tagsDescLbl.Name = "tagsDescLbl";
			tagsDescLbl.Size = new System.Drawing.Size(459, 15);
			tagsDescLbl.TabIndex = 4;
			tagsDescLbl.Text = "Tags are separated by a space. Each tag can contain letters, numbers, and underscores";
			// 
			// titleLbl
			// 
			titleLbl.AutoSize = true;
			titleLbl.Location = new System.Drawing.Point(7, 20);
			titleLbl.Margin = new System.Windows.Forms.Padding(4, 0, 4, 0);
			titleLbl.Name = "titleLbl";
			titleLbl.Size = new System.Drawing.Size(29, 15);
			titleLbl.TabIndex = 0;
			titleLbl.Text = "Title";
			// 
			// titleTb
			// 
			titleTb.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right;
			titleTb.Location = new System.Drawing.Point(7, 40);
			titleTb.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
			titleTb.Name = "titleTb";
			titleTb.Size = new System.Drawing.Size(556, 23);
			titleTb.TabIndex = 1;
			// 
			// descLbl
			// 
			descLbl.AutoSize = true;
			descLbl.Location = new System.Drawing.Point(7, 70);
			descLbl.Margin = new System.Windows.Forms.Padding(4, 0, 4, 0);
			descLbl.Name = "descLbl";
			descLbl.Size = new System.Drawing.Size(66, 15);
			descLbl.TabIndex = 2;
			descLbl.Text = "Description";
			// 
			// descriptionTb
			// 
			descriptionTb.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right;
			descriptionTb.Location = new System.Drawing.Point(7, 90);
			descriptionTb.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
			descriptionTb.Multiline = true;
			descriptionTb.Name = "descriptionTb";
			descriptionTb.ScrollBars = System.Windows.Forms.ScrollBars.Vertical;
			descriptionTb.Size = new System.Drawing.Size(556, 55);
			descriptionTb.TabIndex = 3;
			// 
			// coverPb
			// 
			coverPb.Location = new System.Drawing.Point(12, 12);
			coverPb.Name = "coverPb";
			coverPb.Size = new System.Drawing.Size(80, 80);
			coverPb.TabIndex = 3;
			coverPb.TabStop = false;
			// 
			// detailsTb
			// 
			detailsTb.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right;
			detailsTb.Location = new System.Drawing.Point(98, 12);
			detailsTb.Multiline = true;
			detailsTb.Name = "detailsTb";
			detailsTb.ReadOnly = true;
			detailsTb.ScrollBars = System.Windows.Forms.ScrollBars.Both;
			detailsTb.Size = new System.Drawing.Size(484, 196);
			detailsTb.TabIndex = 3;
			// 
			// tagsGb
			// 
			tagsGb.Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right;
			tagsGb.Controls.Add(titleLbl);
			tagsGb.Controls.Add(titleTb);
			tagsGb.Controls.Add(descLbl);
			tagsGb.Controls.Add(descriptionTb);
			tagsGb.Controls.Add(tagsDescLbl);
			tagsGb.Controls.Add(newTagsTb);
			tagsGb.Location = new System.Drawing.Point(12, 216);
			tagsGb.Name = "tagsGb";
			tagsGb.Size = new System.Drawing.Size(570, 205);
			tagsGb.TabIndex = 0;
			tagsGb.TabStop = false;
			tagsGb.Text = "Edit title, description, and tags";
			// 
			// cancelBtn
			// 
			cancelBtn.Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right;
			cancelBtn.Location = new System.Drawing.Point(494, 566);
			cancelBtn.Name = "cancelBtn";
			cancelBtn.Size = new System.Drawing.Size(88, 27);
			cancelBtn.TabIndex = 7;
			cancelBtn.Text = "Cancel";
			cancelBtn.UseVisualStyleBackColor = true;
			cancelBtn.Click += cancelBtn_Click;
			// 
			// liberatedGb
			// 
			liberatedGb.Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right;
			liberatedGb.Controls.Add(pdfLiberatedCb);
			liberatedGb.Controls.Add(pdfLiberatedLbl);
			liberatedGb.Controls.Add(bookLiberatedCb);
			liberatedGb.Controls.Add(bookLiberatedLbl);
			liberatedGb.Controls.Add(liberatedDescLbl);
			liberatedGb.Location = new System.Drawing.Point(12, 431);
			liberatedGb.Name = "liberatedGb";
			liberatedGb.Size = new System.Drawing.Size(570, 122);
			liberatedGb.TabIndex = 1;
			liberatedGb.TabStop = false;
			liberatedGb.Text = "Liberated status: Whether the book/pdf has been downloaded";
			// 
			// pdfLiberatedCb
			// 
			pdfLiberatedCb.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
			pdfLiberatedCb.FormattingEnabled = true;
			pdfLiberatedCb.Location = new System.Drawing.Point(259, 86);
			pdfLiberatedCb.Name = "pdfLiberatedCb";
			pdfLiberatedCb.Size = new System.Drawing.Size(150, 23);
			pdfLiberatedCb.TabIndex = 4;
			// 
			// pdfLiberatedLbl
			// 
			pdfLiberatedLbl.AutoSize = true;
			pdfLiberatedLbl.Location = new System.Drawing.Point(225, 89);
			pdfLiberatedLbl.Name = "pdfLiberatedLbl";
			pdfLiberatedLbl.Size = new System.Drawing.Size(28, 15);
			pdfLiberatedLbl.TabIndex = 3;
			pdfLiberatedLbl.Text = "PDF";
			// 
			// bookLiberatedCb
			// 
			bookLiberatedCb.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
			bookLiberatedCb.FormattingEnabled = true;
			bookLiberatedCb.Location = new System.Drawing.Point(47, 86);
			bookLiberatedCb.Name = "bookLiberatedCb";
			bookLiberatedCb.Size = new System.Drawing.Size(150, 23);
			bookLiberatedCb.TabIndex = 2;
			// 
			// bookLiberatedLbl
			// 
			bookLiberatedLbl.AutoSize = true;
			bookLiberatedLbl.Location = new System.Drawing.Point(7, 89);
			bookLiberatedLbl.Name = "bookLiberatedLbl";
			bookLiberatedLbl.Size = new System.Drawing.Size(34, 15);
			bookLiberatedLbl.TabIndex = 1;
			bookLiberatedLbl.Text = "Book";
			// 
			// liberatedDescLbl
			// 
			liberatedDescLbl.AutoSize = true;
			liberatedDescLbl.Location = new System.Drawing.Point(20, 31);
			liberatedDescLbl.Name = "liberatedDescLbl";
			liberatedDescLbl.Size = new System.Drawing.Size(312, 30);
			liberatedDescLbl.TabIndex = 0;
			liberatedDescLbl.Text = "To download again next time: change to Download Pending\r\nTo not download: change to Downloaded";
			// 
			// audibleLink
			// 
			audibleLink.Location = new System.Drawing.Point(12, 169);
			audibleLink.Name = "audibleLink";
			audibleLink.Size = new System.Drawing.Size(80, 45);
			audibleLink.TabIndex = 2;
			audibleLink.TabStop = true;
			audibleLink.Text = "Open in\r\nAudible\r\n(browser)";
			audibleLink.TextAlign = System.Drawing.ContentAlignment.TopCenter;
			audibleLink.LinkClicked += audibleLink_LinkClicked;
			// 
			// dolbyAtmosPb
			// 
			dolbyAtmosPb.Image = Properties.Resources.Dolby_Atmos_Vertical_80;
			dolbyAtmosPb.Location = new System.Drawing.Point(12, 112);
			dolbyAtmosPb.Name = "dolbyAtmosPb";
			dolbyAtmosPb.Size = new System.Drawing.Size(80, 36);
			dolbyAtmosPb.SizeMode = System.Windows.Forms.PictureBoxSizeMode.CenterImage;
			dolbyAtmosPb.TabIndex = 6;
			dolbyAtmosPb.TabStop = false;
			// 
			// BookDetailsDialog
			// 
			AcceptButton = saveBtn;
			AutoScaleDimensions = new System.Drawing.SizeF(96F, 96F);
			AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi;
			CancelButton = cancelBtn;
			ClientSize = new System.Drawing.Size(594, 605);
			Controls.Add(dolbyAtmosPb);
			Controls.Add(audibleLink);
			Controls.Add(liberatedGb);
			Controls.Add(cancelBtn);
			Controls.Add(tagsGb);
			Controls.Add(detailsTb);
			Controls.Add(coverPb);
			Controls.Add(saveBtn);
			FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog;
			Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
			MaximizeBox = false;
			MinimizeBox = false;
			Name = "BookDetailsDialog";
			ShowInTaskbar = false;
			StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
			Text = "Book Details";
			((System.ComponentModel.ISupportInitialize)coverPb).EndInit();
			tagsGb.ResumeLayout(false);
			tagsGb.PerformLayout();
			liberatedGb.ResumeLayout(false);
			liberatedGb.PerformLayout();
			((System.ComponentModel.ISupportInitialize)dolbyAtmosPb).EndInit();
			ResumeLayout(false);
			PerformLayout();

		}

		#endregion
		private System.Windows.Forms.Button saveBtn;
        private System.Windows.Forms.TextBox newTagsTb;
        private System.Windows.Forms.Label tagsDescLbl;
		private System.Windows.Forms.Label titleLbl;
		private System.Windows.Forms.TextBox titleTb;
		private System.Windows.Forms.Label descLbl;
		private System.Windows.Forms.TextBox descriptionTb;
		private System.Windows.Forms.PictureBox coverPb;
		private System.Windows.Forms.TextBox detailsTb;
		private System.Windows.Forms.GroupBox tagsGb;
		private System.Windows.Forms.Button cancelBtn;
		private System.Windows.Forms.GroupBox liberatedGb;
		private System.Windows.Forms.ComboBox pdfLiberatedCb;
		private System.Windows.Forms.Label pdfLiberatedLbl;
		private System.Windows.Forms.ComboBox bookLiberatedCb;
		private System.Windows.Forms.Label bookLiberatedLbl;
		private System.Windows.Forms.Label liberatedDescLbl;
        private System.Windows.Forms.LinkLabel audibleLink;
		private System.Windows.Forms.PictureBox dolbyAtmosPb;
	}
}