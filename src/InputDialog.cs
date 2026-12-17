using System;
using System.Drawing;
using System.Windows.Forms;

namespace LiteDesk
{
    /// <summary>简单输入弹窗（重命名用，免引入 Microsoft.VisualBasic）。</summary>
    public class InputDialog : Form
    {
        private TextBox _tb;

        public string Value { get { return _tb.Text.Trim(); } }

        public InputDialog(string caption, string initial)
        {
            Text = caption;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ShowInTaskbar = false;
            ClientSize = new Size(360, 108);
            Font = new Font("Microsoft YaHei UI", 9.5f);

            Label lbl = new Label();
            lbl.Text = caption + "：";
            lbl.AutoSize = true;
            lbl.Location = new Point(14, 14);
            Controls.Add(lbl);

            _tb = new TextBox();
            _tb.Text = initial == null ? "" : initial;
            _tb.Location = new Point(16, 40);
            _tb.Width = 328;
            _tb.SelectAll();
            Controls.Add(_tb);

            Button ok = new Button();
            ok.Text = "确定";
            ok.DialogResult = DialogResult.OK;
            ok.Location = new Point(172, 72);
            ok.Size = new Size(78, 26);
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.DialogResult = DialogResult.Cancel;
            cancel.Location = new Point(262, 72);
            cancel.Size = new Size(78, 26);
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
        }

        public static string Show(string caption, string initial)
        {
            using (InputDialog d = new InputDialog(caption, initial))
            {
                if (d.ShowDialog() == DialogResult.OK) return d.Value;
            }
            return null;
        }
    }
}
