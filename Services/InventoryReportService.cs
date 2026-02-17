using BookEase.Data;
using BookEase.Models;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace BookEase.Services
{
    public class InventoryReportService
    {
        private readonly ApplicationDbContext _context;

        public InventoryReportService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<Book>> GetInventoryDataAsync()
        {
            return await _context.Books.OrderBy(b => b.Title).ToListAsync();
        }

        public byte[] GeneratePdf(List<Book> books)
        {
            QuestPDF.Settings.License = LicenseType.Community;

            var totalBooks = books.Count;
            var lowStockCount = books.Count(b => b.Stock > 0 && b.Stock <= 10);
            var outOfStockCount = books.Count(b => b.Stock <= 0);
            var totalValue = books.Sum(b => b.Price * b.Stock);
            var reportDate = DateTime.Now;

            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(40);
                    page.DefaultTextStyle(x => x.FontSize(10));

                    page.Header().Column(col =>
                    {
                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().Text("BookEase").Bold().FontSize(22).FontColor("#1e40af");
                                c.Item().Text("Monthly Inventory Report").FontSize(12).FontColor("#6b7280");
                            });
                            row.ConstantItem(160).AlignRight().Column(c =>
                            {
                                c.Item().Text(reportDate.ToString("MMMM dd, yyyy")).FontSize(11).Bold().FontColor("#1f2937");
                                c.Item().Text("Generated at " + reportDate.ToString("hh:mm tt")).FontSize(9).FontColor("#9ca3af");
                            });
                        });

                        col.Item().PaddingVertical(12).LineHorizontal(1).LineColor("#e5e7eb");

                        col.Item().PaddingBottom(16).Row(row =>
                        {
                            row.Spacing(12);

                            row.RelativeItem().Border(1).BorderColor("#e5e7eb").Background("#f0f9ff")
                                .Padding(14).Column(c =>
                                {
                                    c.Item().Text("Total Books").FontSize(9).FontColor("#6b7280");
                                    c.Item().Text(totalBooks.ToString("N0")).Bold().FontSize(20).FontColor("#1e40af");
                                });

                            row.RelativeItem().Border(1).BorderColor("#e5e7eb").Background("#fffbeb")
                                .Padding(14).Column(c =>
                                {
                                    c.Item().Text("Low Stock Items").FontSize(9).FontColor("#6b7280");
                                    c.Item().Text(lowStockCount.ToString("N0")).Bold().FontSize(20).FontColor("#d97706");
                                });

                            row.RelativeItem().Border(1).BorderColor("#e5e7eb").Background("#f0fdf4")
                                .Padding(14).Column(c =>
                                {
                                    c.Item().Text("Total Inventory Value").FontSize(9).FontColor("#6b7280");
                                    c.Item().Text("₱" + totalValue.ToString("N2")).Bold().FontSize(16).FontColor("#059669");
                                });
                        });
                    });

                    page.Content().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(3);
                            columns.RelativeColumn(1.5f);
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(1);
                        });

                        table.Header(header =>
                        {
                            var headerStyle = TextStyle.Default.Bold().FontSize(9).FontColor("#374151");

                            header.Cell().Background("#f9fafb").Padding(8).Text("Book Title").Style(headerStyle);
                            header.Cell().Background("#f9fafb").Padding(8).Text("ISBN").Style(headerStyle);
                            header.Cell().Background("#f9fafb").Padding(8).AlignRight().Text("Qty").Style(headerStyle);
                            header.Cell().Background("#f9fafb").Padding(8).AlignRight().Text("Price").Style(headerStyle);
                            header.Cell().Background("#f9fafb").Padding(8).Text("Status").Style(headerStyle);
                        });

                        foreach (var book in books)
                        {
                            var bgColor = books.IndexOf(book) % 2 == 0 ? "#ffffff" : "#fafafa";
                            var status = book.Stock <= 0 ? "Out of Stock" : book.Stock <= 10 ? "Low Stock" : "In Stock";
                            var statusColor = book.Stock <= 0 ? "#dc2626" : book.Stock <= 10 ? "#d97706" : "#059669";

                            table.Cell().Background(bgColor).Padding(8)
                                .Text(book.Title).FontSize(9).FontColor("#1f2937");

                            table.Cell().Background(bgColor).Padding(8)
                                .Text(book.ISBN ?? "N/A").FontSize(9).FontColor("#6b7280").FontFamily("Courier New");

                            table.Cell().Background(bgColor).Padding(8).AlignRight()
                                .Text(book.Stock.ToString()).FontSize(10).Bold().FontColor("#1f2937").FontFamily("Courier New");

                            table.Cell().Background(bgColor).Padding(8).AlignRight()
                                .Text("₱" + book.Price.ToString("N2")).FontSize(9).FontColor("#1f2937").FontFamily("Courier New");

                            table.Cell().Background(bgColor).Padding(8)
                                .Text(status).FontSize(8).Bold().FontColor(statusColor);
                        }
                    });

                    page.Footer().AlignCenter().Text(text =>
                    {
                        text.DefaultTextStyle(x => x.FontSize(8).FontColor("#9ca3af"));
                        text.Span("BookEase Inventory Report - Generated on ");
                        text.Span(reportDate.ToString("MMMM dd, yyyy"));
                        text.Span(" | Page ");
                        text.CurrentPageNumber();
                        text.Span(" of ");
                        text.TotalPages();
                    });
                });
            });

            using var stream = new MemoryStream();
            document.GeneratePdf(stream);
            return stream.ToArray();
        }

        public byte[] GenerateExcel(List<Book> books)
        {
            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("Inventory Report");

            ws.Cell("A1").Value = "BookEase - Monthly Inventory Report";
            ws.Cell("A1").Style.Font.Bold = true;
            ws.Cell("A1").Style.Font.FontSize = 16;
            ws.Cell("A1").Style.Font.FontColor = XLColor.FromHtml("#1e40af");
            ws.Range("A1:E1").Merge();

            ws.Cell("A2").Value = "Generated: " + DateTime.Now.ToString("MMMM dd, yyyy hh:mm tt");
            ws.Cell("A2").Style.Font.FontSize = 10;
            ws.Cell("A2").Style.Font.FontColor = XLColor.FromHtml("#6b7280");
            ws.Range("A2:E2").Merge();

            var totalBooks = books.Count;
            var lowStock = books.Count(b => b.Stock > 0 && b.Stock <= 10);
            var totalValue = books.Sum(b => b.Price * b.Stock);

            ws.Cell("A4").Value = "Total Books:";
            ws.Cell("B4").Value = totalBooks;
            ws.Cell("B4").Style.Font.Bold = true;
            ws.Cell("C4").Value = "Low Stock:";
            ws.Cell("D4").Value = lowStock;
            ws.Cell("D4").Style.Font.Bold = true;
            ws.Cell("A5").Value = "Total Value:";
            ws.Cell("B5").Value = totalValue;
            ws.Cell("B5").Style.NumberFormat.Format = "₱#,##0.00";
            ws.Cell("B5").Style.Font.Bold = true;

            var headerRow = 7;
            string[] headers = { "Book Title", "ISBN", "Current Quantity", "Price (₱)", "Status" };
            for (int i = 0; i < headers.Length; i++)
            {
                var cell = ws.Cell(headerRow, i + 1);
                cell.Value = headers[i];
                cell.Style.Font.Bold = true;
                cell.Style.Font.FontSize = 10;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#f0f9ff");
                cell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
                cell.Style.Border.BottomBorderColor = XLColor.FromHtml("#1e40af");
            }

            var row = headerRow + 1;
            foreach (var book in books)
            {
                var status = book.Stock <= 0 ? "Out of Stock" : book.Stock <= 10 ? "Low Stock" : "In Stock";

                ws.Cell(row, 1).Value = book.Title;
                ws.Cell(row, 2).Value = book.ISBN ?? "N/A";
                ws.Cell(row, 2).Style.Font.FontName = "Courier New";
                ws.Cell(row, 3).Value = book.Stock;
                ws.Cell(row, 3).Style.Font.FontName = "Courier New";
                ws.Cell(row, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                ws.Cell(row, 4).Value = book.Price;
                ws.Cell(row, 4).Style.NumberFormat.Format = "₱#,##0.00";
                ws.Cell(row, 4).Style.Font.FontName = "Courier New";
                ws.Cell(row, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                ws.Cell(row, 5).Value = status;

                if (book.Stock <= 0)
                    ws.Cell(row, 5).Style.Font.FontColor = XLColor.FromHtml("#dc2626");
                else if (book.Stock <= 10)
                    ws.Cell(row, 5).Style.Font.FontColor = XLColor.FromHtml("#d97706");
                else
                    ws.Cell(row, 5).Style.Font.FontColor = XLColor.FromHtml("#059669");

                ws.Cell(row, 5).Style.Font.Bold = true;

                if (row % 2 == 0)
                {
                    for (int c = 1; c <= 5; c++)
                        ws.Cell(row, c).Style.Fill.BackgroundColor = XLColor.FromHtml("#fafafa");
                }

                row++;
            }

            ws.Columns().AdjustToContents();
            ws.Column(1).Width = 35;

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return stream.ToArray();
        }
    }
}
