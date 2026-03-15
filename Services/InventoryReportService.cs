using BookEase.Data;
using BookEase.Models;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace BookEase.Services
{
    public class InventoryReportService
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<InventoryReportService> _logger;
        private readonly byte[]? _logoBytes;

        public InventoryReportService(ApplicationDbContext context, ILogger<InventoryReportService> logger, IWebHostEnvironment environment)
        {
            _context = context;
            _logger = logger;
            _logoBytes = LoadLogoBytes(environment.WebRootPath);
        }

        public async Task<List<InventoryStatusView>> GetInventoryDataAsync(DateTime? from = null, DateTime? to = null)
        {
            try
            {
                // Enforce INNER JOIN between Inventory and Books.
                var joinedItems = await (
                    from i in _context.Inventory
                    join b in _context.Books.Where(x => x.IsActive) on i.BookId equals b.Id
                    orderby b.Title
                    select new InventoryStatusView
                    {
                        BookId = b.Id,
                        Title = b.Title,
                        Author = b.Author,
                        ISBN = b.ISBN,
                        Category = b.Category,
                        Price = b.Price,
                        StocksLeft = i.Quantity,
                        ImageUrl = b.ImageUrl,
                        TotalSold = 0,
                        Status = i.Quantity == 0
                            ? "Out of Stock"
                            : i.Quantity <= i.LowStockThreshold
                                ? "Low Stock"
                                : "In Stock"
                    })
                    .ToListAsync();

                return await ApplySoldCountsAsync(joinedItems, from, to);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to fetch inventory data from Inventory INNER JOIN Books. Falling back to Books table.");
                return await BuildInventoryFromBooksAsync(from, to);
            }
        }

        private async Task<List<InventoryStatusView>> BuildInventoryFromBooksAsync(DateTime? from = null, DateTime? to = null)
        {
            var books = await _context.Books
                .Where(b => b.IsActive)
                .OrderBy(b => b.Title)
                .ToListAsync();

            var items = books.Select(b => new InventoryStatusView
            {
                BookId = b.Id,
                Title = b.Title,
                Author = b.Author,
                ISBN = b.ISBN,
                Category = b.Category,
                Price = b.Price,
                StocksLeft = b.Stock,
                ImageUrl = b.ImageUrl,
                TotalSold = 0,
                Status = b.Stock == 0 ? "Out of Stock" : b.Stock <= 5 ? "Low Stock" : "In Stock"
            }).ToList();

            return await ApplySoldCountsAsync(items, from, to);
        }

        private async Task<List<InventoryStatusView>> ApplySoldCountsAsync(List<InventoryStatusView> items, DateTime? from = null, DateTime? to = null)
        {
            if (!items.Any())
            {
                return items;
            }

            // Rebuild query with date filter directly on orders to keep SQL translation simple.
            var datedSoldRowsQuery =
                from oi in _context.OrderItems
                join o in _context.Orders on oi.OrderId equals o.Id
                where o.IsActive && o.PaymentStatus == "Paid"
                select new { oi.BookId, oi.BookTitle, oi.Quantity, o.OrderDate };

            if (from.HasValue)
            {
                var fromDate = from.Value.Date;
                datedSoldRowsQuery = datedSoldRowsQuery.Where(x => x.OrderDate >= fromDate);
            }

            if (to.HasValue)
            {
                var endExclusive = to.Value.Date.AddDays(1);
                datedSoldRowsQuery = datedSoldRowsQuery.Where(x => x.OrderDate < endExclusive);
            }

            var soldRows = await datedSoldRowsQuery
                .Select(x => new { x.BookId, x.BookTitle, x.Quantity })
                .ToListAsync();

            var soldByBookId = soldRows
                .Where(x => x.BookId.HasValue)
                .GroupBy(x => x.BookId!.Value)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));

            var soldByTitle = soldRows
                .Where(x => !string.IsNullOrWhiteSpace(x.BookTitle))
                .GroupBy(x => x.BookTitle.Trim().ToLowerInvariant())
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));

            foreach (var item in items)
            {
                var sold = 0;
                if (soldByBookId.TryGetValue(item.BookId, out var byId))
                {
                    sold = byId;
                }
                else
                {
                    var titleKey = (item.Title ?? string.Empty).Trim().ToLowerInvariant();
                    if (!string.IsNullOrEmpty(titleKey) && soldByTitle.TryGetValue(titleKey, out var byTitle))
                    {
                        sold = byTitle;
                    }
                }

                item.TotalSold = sold;
            }

            return items;
        }

        public byte[] GeneratePdf(List<InventoryStatusView> items)
        {
            QuestPDF.Settings.License = LicenseType.Community;

            var totalBooks = items.Count;
            var lowStockCount = items.Count(i => i.Status == "Low Stock");
            var outOfStockCount = items.Count(i => i.Status == "Out of Stock");
            var inStockCount = items.Count(i => i.Status == "In Stock");
            var totalValue = items.Sum(i => i.Price * i.StocksLeft);
            var totalSold = items.Sum(i => i.TotalSold);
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
                            row.RelativeItem().Element(c => BrandHeader(c, "Monthly Inventory Report"));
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

                        col.Item().PaddingTop(4).Text($"Stock Status Breakdown: In Stock {inStockCount:N0} | Low Stock {lowStockCount:N0} | Out of Stock {outOfStockCount:N0}")
                            .FontSize(9).FontColor("#6b7280");
                    });

                    page.Content().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(3);
                            columns.RelativeColumn(1.5f);
                            columns.RelativeColumn(0.8f);
                            columns.RelativeColumn(0.8f);
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(1);
                        });

                        table.Header(header =>
                        {
                            var headerStyle = TextStyle.Default.Bold().FontSize(9).FontColor("#374151");

                            header.Cell().Background("#f9fafb").Padding(8).Text("Book Title").Style(headerStyle);
                            header.Cell().Background("#f9fafb").Padding(8).Text("ISBN").Style(headerStyle);
                            header.Cell().Background("#f9fafb").Padding(8).AlignRight().Text("QTY").Style(headerStyle);
                            header.Cell().Background("#f9fafb").Padding(8).AlignRight().Text("Sold").Style(headerStyle);
                            header.Cell().Background("#f9fafb").Padding(8).AlignRight().Text("Price").Style(headerStyle);
                            header.Cell().Background("#f9fafb").Padding(8).Text("Status").Style(headerStyle);
                        });

                        for (int idx = 0; idx < items.Count; idx++)
                        {
                            var item = items[idx];
                            var bgColor = idx % 2 == 0 ? "#ffffff" : "#fafafa";
                            var statusColor = item.Status == "Out of Stock" ? "#dc2626"
                                            : item.Status == "Low Stock" ? "#d97706"
                                            : "#059669";

                            table.Cell().Background(bgColor).Padding(8)
                                .Text(item.Title).FontSize(9).FontColor("#1f2937");

                            table.Cell().Background(bgColor).Padding(8)
                                .Text(item.ISBN ?? "N/A").FontSize(9).FontColor("#6b7280").FontFamily("Courier New");

                            table.Cell().Background(bgColor).Padding(8).AlignRight()
                                .Text(item.StocksLeft.ToString()).FontSize(10).Bold().FontColor("#1f2937").FontFamily("Courier New");

                            table.Cell().Background(bgColor).Padding(8).AlignRight()
                                .Text(item.TotalSold.ToString()).FontSize(10).Bold().FontColor("#1f2937").FontFamily("Courier New");

                            table.Cell().Background(bgColor).Padding(8).AlignRight()
                                .Text("₱" + item.Price.ToString("N2")).FontSize(9).FontColor("#1f2937").FontFamily("Courier New");

                            table.Cell().Background(bgColor).Padding(8)
                                .Text(item.Status).FontSize(8).Bold().FontColor(statusColor);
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

        public byte[] GenerateExcel(List<InventoryStatusView> items)
        {
            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("Inventory Report");

            var colCount = 7;

            ws.Cell("A1").Value = "BookEase - Monthly Inventory Report";
            ws.Cell("A1").Style.Font.Bold = true;
            ws.Cell("A1").Style.Font.FontSize = 16;
            ws.Cell("A1").Style.Font.FontColor = XLColor.FromHtml("#1e40af");
            ws.Range(1, 1, 1, colCount).Merge();

            ws.Cell("A2").Value = "Generated: " + DateTime.Now.ToString("MMMM dd, yyyy hh:mm tt");
            ws.Cell("A2").Style.Font.FontSize = 10;
            ws.Cell("A2").Style.Font.FontColor = XLColor.FromHtml("#6b7280");
            ws.Range(2, 1, 2, colCount).Merge();

            var totalBooks = items.Count;
            var lowStock = items.Count(i => i.Status == "Low Stock");
            var outOfStock = items.Count(i => i.Status == "Out of Stock");
            var totalSold = items.Sum(i => i.TotalSold);
            var totalValue = items.Sum(i => i.Price * i.StocksLeft);

            ws.Cell("A4").Value = "Total Books:";
            ws.Cell("B4").Value = totalBooks;
            ws.Cell("B4").Style.Font.Bold = true;
            ws.Cell("C4").Value = "Low Stock:";
            ws.Cell("D4").Value = lowStock;
            ws.Cell("D4").Style.Font.Bold = true;
            ws.Cell("E4").Value = "Out of Stock:";
            ws.Cell("F4").Value = outOfStock;
            ws.Cell("F4").Style.Font.Bold = true;

            ws.Cell("A5").Value = "Total Books Sold:";
            ws.Cell("B5").Value = totalSold;
            ws.Cell("B5").Style.Font.Bold = true;
            ws.Cell("C5").Value = "Total Inventory Value:";
            ws.Cell("D5").Value = totalValue;
            ws.Cell("D5").Style.NumberFormat.Format = "₱#,##0.00";
            ws.Cell("D5").Style.Font.Bold = true;

            var headerRow = 7;
            string[] headers = { "Book Title", "ISBN", "Category", "QTY", "Books Sold", "Price (₱)", "Status" };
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
            foreach (var item in items)
            {
                ws.Cell(row, 1).Value = item.Title;
                ws.Cell(row, 2).Value = item.ISBN ?? "N/A";
                ws.Cell(row, 2).Style.Font.FontName = "Courier New";
                ws.Cell(row, 3).Value = item.Category ?? "—";
                ws.Cell(row, 4).Value = item.StocksLeft;
                ws.Cell(row, 4).Style.Font.FontName = "Courier New";
                ws.Cell(row, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                ws.Cell(row, 5).Value = item.TotalSold;
                ws.Cell(row, 5).Style.Font.FontName = "Courier New";
                ws.Cell(row, 5).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                ws.Cell(row, 6).Value = item.Price;
                ws.Cell(row, 6).Style.NumberFormat.Format = "₱#,##0.00";
                ws.Cell(row, 6).Style.Font.FontName = "Courier New";
                ws.Cell(row, 6).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                ws.Cell(row, 7).Value = item.Status;

                if (item.Status == "Out of Stock")
                    ws.Cell(row, 7).Style.Font.FontColor = XLColor.FromHtml("#dc2626");
                else if (item.Status == "Low Stock")
                    ws.Cell(row, 7).Style.Font.FontColor = XLColor.FromHtml("#d97706");
                else
                    ws.Cell(row, 7).Style.Font.FontColor = XLColor.FromHtml("#059669");

                ws.Cell(row, 7).Style.Font.Bold = true;

                if (row % 2 == 0)
                {
                    for (int c = 1; c <= colCount; c++)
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

        private void BrandHeader(IContainer container, string subtitle)
        {
            container.Row(row =>
            {
                if (_logoBytes != null)
                {
                    row.ConstantItem(46).Height(46).AlignMiddle().Image(_logoBytes).FitArea();
                }

                row.RelativeItem().PaddingLeft(_logoBytes != null ? 8 : 0).Column(c =>
                {
                    c.Item().Text("BookEase").Bold().FontSize(22).FontColor("#1e40af");
                    c.Item().Text(subtitle).FontSize(12).FontColor("#6b7280");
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
