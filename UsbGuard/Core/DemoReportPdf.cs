using MigraDoc.DocumentObjectModel;
using MigraDoc.Rendering;
using ReportColor = MigraDoc.DocumentObjectModel.Color;

namespace UsbGuard.Core;

public static class DemoReportPdf
{
    public static void Save(DemoReport report, string destination)
    {
        string path = Path.GetFullPath(destination);
        if (!Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Hãy chọn tên tệp có đuôi .pdf.", nameof(destination));

        var document = new Document();
        document.Info.Title = "USB Safe Import - Báo cáo phiên nhập";
        var normal = document.Styles["Normal"]!;
        normal.Font.Name = "Segoe UI";
        normal.Font.Size = 10;
        normal.Font.Color = ReportColor.FromRgb(28, 40, 54);
        normal.ParagraphFormat.SpaceAfter = Unit.FromPoint(4);

        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.TopMargin = Unit.FromCentimeter(1.8);
        section.PageSetup.BottomMargin = Unit.FromCentimeter(1.7);
        section.PageSetup.LeftMargin = Unit.FromCentimeter(1.9);
        section.PageSetup.RightMargin = Unit.FromCentimeter(1.9);

        var title = section.AddParagraph("Báo cáo phiên nhập USB");
        title.Format.Font.Size = 21;
        title.Format.Font.Bold = true;
        title.Format.SpaceAfter = Unit.FromPoint(10);
        AddField(section, "Mã phiên", report.RunId.ToString("N"));
        AddField(section, "Thời gian (UTC)", report.TimeUtc);
        AddField(section, "Nguồn phiên", report.Origin?.Label ?? "Lịch sử cũ");
        if (report.Origin?.AttachmentId is Guid attachment)
            AddField(section, "Phiên gắn USB", attachment.ToString("N"));
        if (report.Origin?.DeviceDecision is { } decision)
            AddField(section, "Quyết định thiết bị", decision == DecisionReason.AllowedOnce ? "Chỉ dùng lần này" : "USB ghi nhớ");
        AddField(section, "Chính sách", "Chỉ xử lý tệp mẫu đã ghim SHA-256 qua các kiểm tra bắt buộc.");
        AddField(section, "Bản ứng dụng lúc nhập", report.AppVersion ?? "Phiên cũ chưa ghi phiên bản");
        AddField(section, "Đối chiếu nhật ký", $"{report.AuditEvents} sự kiện khớp chuỗi và dữ liệu SQLite hiện có.");

        foreach (var file in report.Files)
        {
            var item = file.Result;
            var heading = section.AddParagraph(item.Name);
            heading.Format.SpaceBefore = Unit.FromPoint(12);
            heading.Format.Font.Size = 13;
            heading.Format.Font.Bold = true;
            heading.Format.Font.Color = ReportColor.FromRgb(13, 82, 81);
            heading.Format.KeepWithNext = true;
            AddField(section, "Quyết định đã ghi", item.CanOpen ? "Có thể mở" : "Không thể mở");
            AddField(section, "Kiểm tra và xử lý", item.Reason);
            string cdr = item.OutputHash is null ? "Không ghi nhận đầu ra" : item.FixtureId switch
            {
                DemoFixtureId.RasterPdf => "PDF đã được dựng lại từ ảnh",
                DemoFixtureId.PlainDocx => "DOCX đã được dựng lại từ văn bản",
                DemoFixtureId.ValuesXlsx => "XLSX đã được dựng lại từ các giá trị ô",
                DemoFixtureId.TextPptx => "PPTX đã được dựng lại từ hai hộp văn bản",
                _ => "PNG đã được tái tạo và xác minh"
            };
            AddField(section, "Tái tạo nội dung (CDR)", cdr);
            AddField(section, "SHA-256 đầu vào", item.InputHash ?? "Không ghi nhận");
            AddField(section, "SHA-256 đầu ra", item.OutputHash ?? "Không ghi nhận");
            AddField(section, "Windows Sandbox", file.SandboxStatus.Length == 0 ? "Chưa có yêu cầu mở được ghi nhận" : file.SandboxStatus);
        }

        var footer = section.Footers.Primary.AddParagraph("Trang ");
        footer.Format.Alignment = ParagraphAlignment.Right;
        footer.Format.Font.Size = 9;
        footer.AddPageField();
        footer.AddText(" / ");
        footer.AddNumPagesField();

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var pdf = renderer.PdfDocument;
        string temporary = Path.Combine(Path.GetDirectoryName(path)!, $".usbguard-{Guid.NewGuid():N}.tmp");
        var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (output) pdf.Save(output, closeStream: false);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    static void AddField(Section section, string label, string value)
    {
        var paragraph = section.AddParagraph();
        paragraph.AddFormattedText(label + "  ", TextFormat.Bold);
        paragraph.AddText(value);
    }
}
