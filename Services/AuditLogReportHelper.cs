using BookEase.Models;
using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace BookEase.Services
{
    public static class AuditLogReportHelper
    {
        public static MemoryStream GeneratePdf(List<AuditLog> logs, string? webRootPath = null)
        {
            var logoBytes = LoadLogoBytes(webRootPath);
            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(30);
                    page.Header().Column(col =>
                    {
                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Element(c => BrandHeader(c, logoBytes, "Audit Logs Report"));
                            row.RelativeItem().AlignRight().Text(DateTime.Now.ToString("MMMM dd, yyyy")).FontSize(10).FontColor("#6b7280");
                        });
                        col.Item().PaddingTop(8).LineHorizontal(1).LineColor("#e5e7eb");
                    });
                    page.Content().PaddingVertical(10).Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(1);
                            c.RelativeColumn(2);
                            c.RelativeColumn(1);
                            c.RelativeColumn(1);
                            c.RelativeColumn(1);
                            c.RelativeColumn(2);
                            c.RelativeColumn(1.5f);
                        });
                        var headers = new[] { "Log ID", "User", "Role", "Action", "Module", "Date & Time", "IP Address" };
                        foreach (var h in headers)
                            table.Cell().Background("#f1f5f9").Padding(6).Text(h).FontSize(8).Bold();
                        foreach (var l in logs)
                        {
                            table.Cell().BorderBottom(1).BorderColor("#f1f5f9").Padding(6).Text($"LOG-{l.Id}").FontSize(8);
                            table.Cell().BorderBottom(1).BorderColor("#f1f5f9").Padding(6).Text(l.UserEmail).FontSize(8);
                            table.Cell().BorderBottom(1).BorderColor("#f1f5f9").Padding(6).Text(l.UserRole).FontSize(8);
                            table.Cell().BorderBottom(1).BorderColor("#f1f5f9").Padding(6).Text(l.Action).FontSize(8);
                            table.Cell().BorderBottom(1).BorderColor("#f1f5f9").Padding(6).Text(l.Module).FontSize(8);
                            table.Cell().BorderBottom(1).BorderColor("#f1f5f9").Padding(6).Text(l.Timestamp.ToString("MMM dd, yyyy h:mm tt")).FontSize(8);
                            table.Cell().BorderBottom(1).BorderColor("#f1f5f9").Padding(6).Text(l.IpAddress).FontSize(8);
                        }
                    });
                });
            });
            var stream = new MemoryStream();
            document.GeneratePdf(stream);
            stream.Position = 0;
            return stream;
        }

        public static MemoryStream GenerateExcel(List<AuditLog> logs)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("Audit Logs");
            var headers = new[] { "Log ID", "User", "Role", "Action", "Module", "Date & Time", "IP Address", "Details" };
            for (int i = 0; i < headers.Length; i++)
            {
                ws.Cell(1, i + 1).Value = headers[i];
                ws.Cell(1, i + 1).Style.Font.Bold = true;
                ws.Cell(1, i + 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#f1f5f9");
            }
            int row = 2;
            foreach (var l in logs)
            {
                ws.Cell(row, 1).Value = $"LOG-{l.Id}";
                ws.Cell(row, 2).Value = l.UserEmail;
                ws.Cell(row, 3).Value = l.UserRole;
                ws.Cell(row, 4).Value = l.Action;
                ws.Cell(row, 5).Value = l.Module;
                ws.Cell(row, 6).Value = l.Timestamp.ToString("MMM dd, yyyy h:mm tt");
                ws.Cell(row, 7).Value = l.IpAddress;
                ws.Cell(row, 8).Value = l.Details;
                row++;
            }
            ws.Columns().AdjustToContents();
            var stream = new MemoryStream();
            wb.SaveAs(stream);
            stream.Position = 0;
            return stream;
        }

        private static void BrandHeader(IContainer container, byte[]? logoBytes, string title)
        {
            container.Row(row =>
            {
                if (logoBytes != null)
                {
                    row.ConstantItem(42).Height(42).AlignMiddle().Image(logoBytes).FitArea();
                }

                row.RelativeItem().PaddingLeft(logoBytes != null ? 8 : 0).Column(c =>
                {
                    c.Item().Text("BookEase").FontSize(18).Bold().FontColor("#1e3a5f");
                    c.Item().Text(title).FontSize(11).FontColor("#6b7280");
                });
            });
        }

        private static byte[]? LoadLogoBytes(string? webRootPath)
        {
            if (string.IsNullOrWhiteSpace(webRootPath))
            {
                return null;
            }

            var logoPath = Path.Combine(webRootPath, "logo.png");
            if (!File.Exists(logoPath))
            {
                return null;
            }

            return File.ReadAllBytes(logoPath);
        }
    }
}
