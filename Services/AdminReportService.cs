using BookEase.Data;
using BookEase.Models;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace BookEase.Services
{
    public class AdminReportService
    {
        private readonly ApplicationDbContext _context;

        public AdminReportService(ApplicationDbContext context)
        {
            _context = context;
        }

        // ═══════════════════════════════════════════════════
        //  ORDERS
        // ═══════════════════════════════════════════════════

        public byte[] GenerateOrdersPdf(List<Order> orders)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            var reportDate = DateTime.Now;
            var totalOrders = orders.Count;
            var totalRevenue = orders.Where(o => o.PaymentStatus == "Paid").Sum(o => o.TotalAmount);
            var pendingCount = orders.Count(o => o.ShippingStatus == "Pending");
            var deliveredCount = orders.Count(o => o.ShippingStatus == "Delivered");

            var doc = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(35);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Header().Column(col =>
                    {
                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().Text("BookEase").Bold().FontSize(22).FontColor("#1e40af");
                                c.Item().Text("Monthly Orders Report").FontSize(12).FontColor("#6b7280");
                            });
                            row.ConstantItem(160).AlignRight().Column(c =>
                            {
                                c.Item().Text(reportDate.ToString("MMMM dd, yyyy")).FontSize(11).Bold().FontColor("#1f2937");
                                c.Item().Text("Generated at " + reportDate.ToString("hh:mm tt")).FontSize(9).FontColor("#9ca3af");
                            });
                        });
                        col.Item().PaddingVertical(10).LineHorizontal(1).LineColor("#e5e7eb");

                        col.Item().PaddingBottom(14).Row(row =>
                        {
                            row.Spacing(12);
                            SummaryCard(row, "Total Orders", totalOrders.ToString("N0"), "#1e40af", "#f0f9ff");
                            SummaryCard(row, "Total Revenue (Paid)", "₱" + totalRevenue.ToString("N2"), "#059669", "#f0fdf4");
                            SummaryCard(row, "Pending", pendingCount.ToString("N0"), "#d97706", "#fffbeb");
                            SummaryCard(row, "Delivered", deliveredCount.ToString("N0"), "#059669", "#f0fdf4");
                        });
                    });

                    page.Content().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(1.2f);
                            columns.RelativeColumn(2);
                            columns.RelativeColumn(1.3f);
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(1);
                        });

                        var hs = TextStyle.Default.Bold().FontSize(8).FontColor("#374151");
                        table.Header(h =>
                        {
                            h.Cell().Background("#f9fafb").Padding(7).Text("Order #").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Customer").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Date").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Items").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).AlignRight().Text("Total").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Payment").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Shipping").Style(hs);
                        });

                        int idx = 0;
                        foreach (var o in orders)
                        {
                            var bg = idx++ % 2 == 0 ? "#ffffff" : "#fafafa";
                            table.Cell().Background(bg).Padding(7).Text(o.OrderNumber).FontSize(8).FontColor("#1e40af").FontFamily("Courier New");
                            table.Cell().Background(bg).Padding(7).Text(o.User?.FullName ?? "N/A").FontSize(8).FontColor("#1f2937");
                            table.Cell().Background(bg).Padding(7).Text(o.OrderDate.ToString("MMM dd, yyyy")).FontSize(8).FontColor("#6b7280");
                            table.Cell().Background(bg).Padding(7).Text((o.Items?.Count ?? 0).ToString()).FontSize(8).FontColor("#6b7280").FontFamily("Courier New");
                            table.Cell().Background(bg).Padding(7).AlignRight().Text("₱" + o.TotalAmount.ToString("N2")).FontSize(8).Bold().FontColor("#1f2937").FontFamily("Courier New");
                            table.Cell().Background(bg).Padding(7).Text(o.PaymentStatus).FontSize(8).Bold().FontColor(StatusColor(o.PaymentStatus));
                            table.Cell().Background(bg).Padding(7).Text(o.ShippingStatus).FontSize(8).Bold().FontColor(ShipColor(o.ShippingStatus));
                        }
                    });

                    page.Footer().AlignCenter().Text(text =>
                    {
                        text.DefaultTextStyle(x => x.FontSize(8).FontColor("#9ca3af"));
                        text.Span("BookEase Orders Report - ");
                        text.Span(reportDate.ToString("MMMM dd, yyyy"));
                        text.Span(" | Page ");
                        text.CurrentPageNumber();
                        text.Span(" of ");
                        text.TotalPages();
                    });
                });
            });

            using var ms = new MemoryStream();
            doc.GeneratePdf(ms);
            return ms.ToArray();
        }

        public byte[] GenerateOrdersExcel(List<Order> orders)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("Orders Report");
            ExcelHeader(ws, "Monthly Orders Report", 7);

            string[] headers = { "Order #", "Customer", "Date", "Items", "Total (₱)", "Payment", "Shipping" };
            ExcelTableHeader(ws, 7, headers);

            int row = 8;
            foreach (var o in orders)
            {
                ws.Cell(row, 1).Value = o.OrderNumber;
                ws.Cell(row, 1).Style.Font.FontName = "Courier New";
                ws.Cell(row, 2).Value = o.User?.FullName ?? "N/A";
                ws.Cell(row, 3).Value = o.OrderDate.ToString("MMM dd, yyyy");
                ws.Cell(row, 4).Value = o.Items?.Count ?? 0;
                ws.Cell(row, 5).Value = o.TotalAmount;
                ws.Cell(row, 5).Style.NumberFormat.Format = "₱#,##0.00";
                ws.Cell(row, 5).Style.Font.FontName = "Courier New";
                ws.Cell(row, 6).Value = o.PaymentStatus;
                ws.Cell(row, 7).Value = o.ShippingStatus;
                StripeRow(ws, row, 7);
                row++;
            }
            ws.Columns().AdjustToContents();
            ws.Column(2).Width = 25;

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }

        // ═══════════════════════════════════════════════════
        //  PAYMENTS
        // ═══════════════════════════════════════════════════

        public byte[] GeneratePaymentsPdf(List<Payment> payments)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            var reportDate = DateTime.Now;
            var totalPaid = payments.Where(p => p.PaymentStatus == "Paid").Sum(p => p.Amount);
            var totalPending = payments.Where(p => p.PaymentStatus == "Pending").Sum(p => p.Amount);
            var totalRefunded = payments.Where(p => p.PaymentStatus == "Refunded").Sum(p => p.Amount);

            var doc = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(35);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Header().Column(col =>
                    {
                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().Text("BookEase").Bold().FontSize(22).FontColor("#1e40af");
                                c.Item().Text("Monthly Payments Report").FontSize(12).FontColor("#6b7280");
                            });
                            row.ConstantItem(160).AlignRight().Column(c =>
                            {
                                c.Item().Text(reportDate.ToString("MMMM dd, yyyy")).FontSize(11).Bold().FontColor("#1f2937");
                                c.Item().Text("Generated at " + reportDate.ToString("hh:mm tt")).FontSize(9).FontColor("#9ca3af");
                            });
                        });
                        col.Item().PaddingVertical(10).LineHorizontal(1).LineColor("#e5e7eb");
                        col.Item().PaddingBottom(14).Row(row =>
                        {
                            row.Spacing(12);
                            SummaryCard(row, "Total Payments", payments.Count.ToString("N0"), "#1e40af", "#f0f9ff");
                            SummaryCard(row, "Total Paid", "₱" + totalPaid.ToString("N2"), "#059669", "#f0fdf4");
                            SummaryCard(row, "Total Pending", "₱" + totalPending.ToString("N2"), "#d97706", "#fffbeb");
                            SummaryCard(row, "Total Refunded", "₱" + totalRefunded.ToString("N2"), "#dc2626", "#fef2f2");
                        });
                    });

                    page.Content().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(1.5f);
                            columns.RelativeColumn(2);
                            columns.RelativeColumn(1.3f);
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(1);
                        });

                        var hs = TextStyle.Default.Bold().FontSize(8).FontColor("#374151");
                        table.Header(h =>
                        {
                            h.Cell().Background("#f9fafb").Padding(7).Text("ID").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Order #").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Customer").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Date").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).AlignRight().Text("Amount").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Method").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Status").Style(hs);
                        });

                        int idx = 0;
                        foreach (var p in payments)
                        {
                            var bg = idx++ % 2 == 0 ? "#ffffff" : "#fafafa";
                            table.Cell().Background(bg).Padding(7).Text(p.Id.ToString()).FontSize(8).FontColor("#6b7280").FontFamily("Courier New");
                            table.Cell().Background(bg).Padding(7).Text(p.Order?.OrderNumber ?? "N/A").FontSize(8).FontColor("#1e40af").FontFamily("Courier New");
                            table.Cell().Background(bg).Padding(7).Text(p.Order?.User?.FullName ?? "N/A").FontSize(8).FontColor("#1f2937");
                            table.Cell().Background(bg).Padding(7).Text(p.PaymentDate.ToString("MMM dd, yyyy")).FontSize(8).FontColor("#6b7280");
                            table.Cell().Background(bg).Padding(7).AlignRight().Text("₱" + p.Amount.ToString("N2")).FontSize(8).Bold().FontColor("#1f2937").FontFamily("Courier New");
                            table.Cell().Background(bg).Padding(7).Text(p.PaymentMethod ?? "N/A").FontSize(8).FontColor("#6b7280");
                            table.Cell().Background(bg).Padding(7).Text(p.PaymentStatus).FontSize(8).Bold().FontColor(StatusColor(p.PaymentStatus));
                        }
                    });

                    page.Footer().AlignCenter().Text(text =>
                    {
                        text.DefaultTextStyle(x => x.FontSize(8).FontColor("#9ca3af"));
                        text.Span("BookEase Payments Report - ");
                        text.Span(reportDate.ToString("MMMM dd, yyyy"));
                        text.Span(" | Page ");
                        text.CurrentPageNumber();
                        text.Span(" of ");
                        text.TotalPages();
                    });
                });
            });

            using var ms = new MemoryStream();
            doc.GeneratePdf(ms);
            return ms.ToArray();
        }

        public byte[] GeneratePaymentsExcel(List<Payment> payments)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("Payments Report");
            ExcelHeader(ws, "Monthly Payments Report", 7);

            string[] headers = { "ID", "Order #", "Customer", "Date", "Amount (₱)", "Method", "Status" };
            ExcelTableHeader(ws, 7, headers);

            int row = 8;
            foreach (var p in payments)
            {
                ws.Cell(row, 1).Value = p.Id;
                ws.Cell(row, 2).Value = p.Order?.OrderNumber ?? "N/A";
                ws.Cell(row, 2).Style.Font.FontName = "Courier New";
                ws.Cell(row, 3).Value = p.Order?.User?.FullName ?? "N/A";
                ws.Cell(row, 4).Value = p.PaymentDate.ToString("MMM dd, yyyy");
                ws.Cell(row, 5).Value = p.Amount;
                ws.Cell(row, 5).Style.NumberFormat.Format = "₱#,##0.00";
                ws.Cell(row, 5).Style.Font.FontName = "Courier New";
                ws.Cell(row, 6).Value = p.PaymentMethod ?? "N/A";
                ws.Cell(row, 7).Value = p.PaymentStatus;
                StripeRow(ws, row, 7);
                row++;
            }
            ws.Columns().AdjustToContents();

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }

        // ═══════════════════════════════════════════════════
        //  CUSTOMERS
        // ═══════════════════════════════════════════════════

        public byte[] GenerateCustomersPdf(List<User> customers)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            var reportDate = DateTime.Now;
            var activeCount = customers.Count(c => c.Status == "Active");
            var inactiveCount = customers.Count(c => c.Status != "Active");

            var doc = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(35);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Header().Column(col =>
                    {
                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().Text("BookEase").Bold().FontSize(22).FontColor("#1e40af");
                                c.Item().Text("Monthly Customer Report").FontSize(12).FontColor("#6b7280");
                            });
                            row.ConstantItem(160).AlignRight().Column(c =>
                            {
                                c.Item().Text(reportDate.ToString("MMMM dd, yyyy")).FontSize(11).Bold().FontColor("#1f2937");
                                c.Item().Text("Generated at " + reportDate.ToString("hh:mm tt")).FontSize(9).FontColor("#9ca3af");
                            });
                        });
                        col.Item().PaddingVertical(10).LineHorizontal(1).LineColor("#e5e7eb");
                        col.Item().PaddingBottom(14).Row(row =>
                        {
                            row.Spacing(12);
                            SummaryCard(row, "Total Customers", customers.Count.ToString("N0"), "#1e40af", "#f0f9ff");
                            SummaryCard(row, "Active", activeCount.ToString("N0"), "#059669", "#f0fdf4");
                            SummaryCard(row, "Inactive", inactiveCount.ToString("N0"), "#dc2626", "#fef2f2");
                        });
                    });

                    page.Content().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(0.5f);
                            columns.RelativeColumn(2);
                            columns.RelativeColumn(2.5f);
                            columns.RelativeColumn(1.3f);
                            columns.RelativeColumn(1);
                        });

                        var hs = TextStyle.Default.Bold().FontSize(8).FontColor("#374151");
                        table.Header(h =>
                        {
                            h.Cell().Background("#f9fafb").Padding(7).Text("ID").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Full Name").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Email").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Joined").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Status").Style(hs);
                        });

                        int idx = 0;
                        foreach (var c in customers)
                        {
                            var bg = idx++ % 2 == 0 ? "#ffffff" : "#fafafa";
                            table.Cell().Background(bg).Padding(7).Text(c.Id.ToString()).FontSize(8).FontColor("#6b7280").FontFamily("Courier New");
                            table.Cell().Background(bg).Padding(7).Text(c.FullName).FontSize(8).FontColor("#1f2937");
                            table.Cell().Background(bg).Padding(7).Text(c.Email).FontSize(8).FontColor("#6b7280").FontFamily("Courier New");
                            table.Cell().Background(bg).Padding(7).Text(c.CreatedAt.ToString("MMM dd, yyyy")).FontSize(8).FontColor("#6b7280");
                            table.Cell().Background(bg).Padding(7).Text(c.Status).FontSize(8).Bold().FontColor(c.Status == "Active" ? "#059669" : "#dc2626");
                        }
                    });

                    page.Footer().AlignCenter().Text(text =>
                    {
                        text.DefaultTextStyle(x => x.FontSize(8).FontColor("#9ca3af"));
                        text.Span("BookEase Customer Report - ");
                        text.Span(reportDate.ToString("MMMM dd, yyyy"));
                        text.Span(" | Page ");
                        text.CurrentPageNumber();
                        text.Span(" of ");
                        text.TotalPages();
                    });
                });
            });

            using var ms = new MemoryStream();
            doc.GeneratePdf(ms);
            return ms.ToArray();
        }

        public byte[] GenerateCustomersExcel(List<User> customers)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("Customers Report");
            ExcelHeader(ws, "Monthly Customer Report", 5);

            string[] headers = { "ID", "Full Name", "Email", "Joined", "Status" };
            ExcelTableHeader(ws, 7, headers);

            int row = 8;
            foreach (var c in customers)
            {
                ws.Cell(row, 1).Value = c.Id;
                ws.Cell(row, 2).Value = c.FullName;
                ws.Cell(row, 3).Value = c.Email;
                ws.Cell(row, 3).Style.Font.FontName = "Courier New";
                ws.Cell(row, 4).Value = c.CreatedAt.ToString("MMM dd, yyyy");
                ws.Cell(row, 5).Value = c.Status;
                StripeRow(ws, row, 5);
                row++;
            }
            ws.Columns().AdjustToContents();
            ws.Column(2).Width = 25;
            ws.Column(3).Width = 30;

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }

        // ═══════════════════════════════════════════════════
        //  BOOKS
        // ═══════════════════════════════════════════════════

        public byte[] GenerateBooksPdf(List<Book> books)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            var reportDate = DateTime.Now;
            var totalValue = books.Sum(b => b.Price * b.Stock);

            var doc = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(35);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Header().Column(col =>
                    {
                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().Text("BookEase").Bold().FontSize(22).FontColor("#1e40af");
                                c.Item().Text("Monthly Book Catalog Report").FontSize(12).FontColor("#6b7280");
                            });
                            row.ConstantItem(160).AlignRight().Column(c =>
                            {
                                c.Item().Text(reportDate.ToString("MMMM dd, yyyy")).FontSize(11).Bold().FontColor("#1f2937");
                                c.Item().Text("Generated at " + reportDate.ToString("hh:mm tt")).FontSize(9).FontColor("#9ca3af");
                            });
                        });
                        col.Item().PaddingVertical(10).LineHorizontal(1).LineColor("#e5e7eb");
                        col.Item().PaddingBottom(14).Row(row =>
                        {
                            row.Spacing(12);
                            SummaryCard(row, "Total Books", books.Count.ToString("N0"), "#1e40af", "#f0f9ff");
                            SummaryCard(row, "Categories", books.Select(b => b.Category).Distinct().Count().ToString("N0"), "#7c3aed", "#f5f3ff");
                            SummaryCard(row, "Total Value", "₱" + totalValue.ToString("N2"), "#059669", "#f0fdf4");
                        });
                    });

                    page.Content().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(2.5f);
                            columns.RelativeColumn(2);
                            columns.RelativeColumn(1.2f);
                            columns.RelativeColumn(1.2f);
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(1);
                        });

                        var hs = TextStyle.Default.Bold().FontSize(8).FontColor("#374151");
                        table.Header(h =>
                        {
                            h.Cell().Background("#f9fafb").Padding(7).Text("Title").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Author").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("ISBN").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Category").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).AlignRight().Text("Price").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).AlignRight().Text("Stock").Style(hs);
                        });

                        int idx = 0;
                        foreach (var b in books)
                        {
                            var bg = idx++ % 2 == 0 ? "#ffffff" : "#fafafa";
                            table.Cell().Background(bg).Padding(7).Text(b.Title).FontSize(8).FontColor("#1f2937");
                            table.Cell().Background(bg).Padding(7).Text(b.Author).FontSize(8).FontColor("#6b7280");
                            table.Cell().Background(bg).Padding(7).Text(b.ISBN ?? "N/A").FontSize(8).FontColor("#6b7280").FontFamily("Courier New");
                            table.Cell().Background(bg).Padding(7).Text(b.Category ?? "General").FontSize(8).FontColor("#6b7280");
                            table.Cell().Background(bg).Padding(7).AlignRight().Text("₱" + b.Price.ToString("N2")).FontSize(8).FontFamily("Courier New").FontColor("#1f2937");
                            table.Cell().Background(bg).Padding(7).AlignRight().Text(b.Stock.ToString()).FontSize(8).Bold().FontFamily("Courier New").FontColor(b.Stock <= 0 ? "#dc2626" : b.Stock <= 10 ? "#d97706" : "#1f2937");
                        }
                    });

                    page.Footer().AlignCenter().Text(text =>
                    {
                        text.DefaultTextStyle(x => x.FontSize(8).FontColor("#9ca3af"));
                        text.Span("BookEase Book Catalog Report - ");
                        text.Span(reportDate.ToString("MMMM dd, yyyy"));
                        text.Span(" | Page ");
                        text.CurrentPageNumber();
                        text.Span(" of ");
                        text.TotalPages();
                    });
                });
            });

            using var ms = new MemoryStream();
            doc.GeneratePdf(ms);
            return ms.ToArray();
        }

        public byte[] GenerateBooksExcel(List<Book> books)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("Books Report");
            ExcelHeader(ws, "Monthly Book Catalog Report", 6);

            string[] headers = { "Title", "Author", "ISBN", "Category", "Price (₱)", "Stock" };
            ExcelTableHeader(ws, 7, headers);

            int row = 8;
            foreach (var b in books)
            {
                ws.Cell(row, 1).Value = b.Title;
                ws.Cell(row, 2).Value = b.Author;
                ws.Cell(row, 3).Value = b.ISBN ?? "N/A";
                ws.Cell(row, 3).Style.Font.FontName = "Courier New";
                ws.Cell(row, 4).Value = b.Category ?? "General";
                ws.Cell(row, 5).Value = b.Price;
                ws.Cell(row, 5).Style.NumberFormat.Format = "₱#,##0.00";
                ws.Cell(row, 5).Style.Font.FontName = "Courier New";
                ws.Cell(row, 6).Value = b.Stock;
                ws.Cell(row, 6).Style.Font.FontName = "Courier New";
                StripeRow(ws, row, 6);
                row++;
            }
            ws.Columns().AdjustToContents();
            ws.Column(1).Width = 30;

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }

        // ═══════════════════════════════════════════════════
        //  INVOICES
        // ═══════════════════════════════════════════════════

        public byte[] GenerateInvoicesPdf(List<Invoice> invoices)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            var reportDate = DateTime.Now;
            var totalAmount = invoices.Sum(i => i.Amount);

            var doc = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(35);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Header().Column(col =>
                    {
                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().Text("BookEase").Bold().FontSize(22).FontColor("#1e40af");
                                c.Item().Text("Monthly Invoice Report").FontSize(12).FontColor("#6b7280");
                            });
                            row.ConstantItem(160).AlignRight().Column(c =>
                            {
                                c.Item().Text(reportDate.ToString("MMMM dd, yyyy")).FontSize(11).Bold().FontColor("#1f2937");
                                c.Item().Text("Generated at " + reportDate.ToString("hh:mm tt")).FontSize(9).FontColor("#9ca3af");
                            });
                        });
                        col.Item().PaddingVertical(10).LineHorizontal(1).LineColor("#e5e7eb");
                        col.Item().PaddingBottom(14).Row(row =>
                        {
                            row.Spacing(12);
                            SummaryCard(row, "Total Invoices", invoices.Count.ToString("N0"), "#1e40af", "#f0f9ff");
                            SummaryCard(row, "Total Amount", "₱" + totalAmount.ToString("N2"), "#059669", "#f0fdf4");
                        });
                    });

                    page.Content().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(1.5f);
                            columns.RelativeColumn(1.5f);
                            columns.RelativeColumn(2);
                            columns.RelativeColumn(1.5f);
                            columns.RelativeColumn(1.5f);
                        });

                        var hs = TextStyle.Default.Bold().FontSize(8).FontColor("#374151");
                        table.Header(h =>
                        {
                            h.Cell().Background("#f9fafb").Padding(7).Text("Invoice #").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Order #").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Customer").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Date").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).AlignRight().Text("Amount").Style(hs);
                        });

                        int idx = 0;
                        foreach (var i in invoices)
                        {
                            var bg = idx++ % 2 == 0 ? "#ffffff" : "#fafafa";
                            table.Cell().Background(bg).Padding(7).Text(i.InvoiceNumber).FontSize(8).FontColor("#1e40af").FontFamily("Courier New");
                            table.Cell().Background(bg).Padding(7).Text(i.Order?.OrderNumber ?? "N/A").FontSize(8).FontColor("#6b7280").FontFamily("Courier New");
                            table.Cell().Background(bg).Padding(7).Text(i.Order?.User?.FullName ?? "N/A").FontSize(8).FontColor("#1f2937");
                            table.Cell().Background(bg).Padding(7).Text(i.InvoiceDate.ToString("MMM dd, yyyy")).FontSize(8).FontColor("#6b7280");
                            table.Cell().Background(bg).Padding(7).AlignRight().Text("₱" + i.Amount.ToString("N2")).FontSize(8).Bold().FontColor("#1f2937").FontFamily("Courier New");
                        }
                    });

                    page.Footer().AlignCenter().Text(text =>
                    {
                        text.DefaultTextStyle(x => x.FontSize(8).FontColor("#9ca3af"));
                        text.Span("BookEase Invoice Report - ");
                        text.Span(reportDate.ToString("MMMM dd, yyyy"));
                        text.Span(" | Page ");
                        text.CurrentPageNumber();
                        text.Span(" of ");
                        text.TotalPages();
                    });
                });
            });

            using var ms = new MemoryStream();
            doc.GeneratePdf(ms);
            return ms.ToArray();
        }

        public byte[] GenerateInvoicesExcel(List<Invoice> invoices)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("Invoices Report");
            ExcelHeader(ws, "Monthly Invoice Report", 5);

            string[] headers = { "Invoice #", "Order #", "Customer", "Date", "Amount (₱)" };
            ExcelTableHeader(ws, 7, headers);

            int row = 8;
            foreach (var i in invoices)
            {
                ws.Cell(row, 1).Value = i.InvoiceNumber;
                ws.Cell(row, 1).Style.Font.FontName = "Courier New";
                ws.Cell(row, 2).Value = i.Order?.OrderNumber ?? "N/A";
                ws.Cell(row, 2).Style.Font.FontName = "Courier New";
                ws.Cell(row, 3).Value = i.Order?.User?.FullName ?? "N/A";
                ws.Cell(row, 4).Value = i.InvoiceDate.ToString("MMM dd, yyyy");
                ws.Cell(row, 5).Value = i.Amount;
                ws.Cell(row, 5).Style.NumberFormat.Format = "₱#,##0.00";
                ws.Cell(row, 5).Style.Font.FontName = "Courier New";
                StripeRow(ws, row, 5);
                row++;
            }
            ws.Columns().AdjustToContents();

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }

        // ═══════════════════════════════════════════════════
        //  SUPPORT
        // ═══════════════════════════════════════════════════

        public byte[] GenerateSupportPdf(List<SupportTicket> tickets)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            var reportDate = DateTime.Now;
            var openCount = tickets.Count(t => t.Status == "Open");
            var resolvedCount = tickets.Count(t => t.Status == "Resolved" || t.Status == "Closed");

            var doc = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(35);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Header().Column(col =>
                    {
                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().Text("BookEase").Bold().FontSize(22).FontColor("#1e40af");
                                c.Item().Text("Monthly Support Report").FontSize(12).FontColor("#6b7280");
                            });
                            row.ConstantItem(160).AlignRight().Column(c =>
                            {
                                c.Item().Text(reportDate.ToString("MMMM dd, yyyy")).FontSize(11).Bold().FontColor("#1f2937");
                                c.Item().Text("Generated at " + reportDate.ToString("hh:mm tt")).FontSize(9).FontColor("#9ca3af");
                            });
                        });
                        col.Item().PaddingVertical(10).LineHorizontal(1).LineColor("#e5e7eb");
                        col.Item().PaddingBottom(14).Row(row =>
                        {
                            row.Spacing(12);
                            SummaryCard(row, "Total Tickets", tickets.Count.ToString("N0"), "#1e40af", "#f0f9ff");
                            SummaryCard(row, "Open", openCount.ToString("N0"), "#d97706", "#fffbeb");
                            SummaryCard(row, "Resolved / Closed", resolvedCount.ToString("N0"), "#059669", "#f0fdf4");
                        });
                    });

                    page.Content().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(2);
                            columns.RelativeColumn(2.5f);
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(1.3f);
                            columns.RelativeColumn(1.3f);
                        });

                        var hs = TextStyle.Default.Bold().FontSize(8).FontColor("#374151");
                        table.Header(h =>
                        {
                            h.Cell().Background("#f9fafb").Padding(7).Text("Ticket #").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Customer").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Subject").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Priority").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Status").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Created").Style(hs);
                            h.Cell().Background("#f9fafb").Padding(7).Text("Resolved").Style(hs);
                        });

                        int idx = 0;
                        foreach (var t in tickets)
                        {
                            var bg = idx++ % 2 == 0 ? "#ffffff" : "#fafafa";
                            table.Cell().Background(bg).Padding(7).Text(t.TicketNumber).FontSize(8).FontColor("#1e40af").FontFamily("Courier New");
                            table.Cell().Background(bg).Padding(7).Text(t.User?.FullName ?? "N/A").FontSize(8).FontColor("#1f2937");
                            table.Cell().Background(bg).Padding(7).Text(t.Subject).FontSize(8).FontColor("#6b7280");
                            table.Cell().Background(bg).Padding(7).Text(t.Priority).FontSize(8).Bold().FontColor(PriorityColor(t.Priority));
                            table.Cell().Background(bg).Padding(7).Text(t.Status).FontSize(8).Bold().FontColor(TicketStatusColor(t.Status));
                            table.Cell().Background(bg).Padding(7).Text(t.CreatedDate.ToString("MMM dd, yyyy")).FontSize(8).FontColor("#6b7280");
                            table.Cell().Background(bg).Padding(7).Text(t.ResolvedDate?.ToString("MMM dd, yyyy") ?? "-").FontSize(8).FontColor("#6b7280");
                        }
                    });

                    page.Footer().AlignCenter().Text(text =>
                    {
                        text.DefaultTextStyle(x => x.FontSize(8).FontColor("#9ca3af"));
                        text.Span("BookEase Support Report - ");
                        text.Span(reportDate.ToString("MMMM dd, yyyy"));
                        text.Span(" | Page ");
                        text.CurrentPageNumber();
                        text.Span(" of ");
                        text.TotalPages();
                    });
                });
            });

            using var ms = new MemoryStream();
            doc.GeneratePdf(ms);
            return ms.ToArray();
        }

        public byte[] GenerateSupportExcel(List<SupportTicket> tickets)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("Support Report");
            ExcelHeader(ws, "Monthly Support Report", 7);

            string[] headers = { "Ticket #", "Customer", "Subject", "Priority", "Status", "Created", "Resolved" };
            ExcelTableHeader(ws, 7, headers);

            int row = 8;
            foreach (var t in tickets)
            {
                ws.Cell(row, 1).Value = t.TicketNumber;
                ws.Cell(row, 1).Style.Font.FontName = "Courier New";
                ws.Cell(row, 2).Value = t.User?.FullName ?? "N/A";
                ws.Cell(row, 3).Value = t.Subject;
                ws.Cell(row, 4).Value = t.Priority;
                ws.Cell(row, 5).Value = t.Status;
                ws.Cell(row, 6).Value = t.CreatedDate.ToString("MMM dd, yyyy");
                ws.Cell(row, 7).Value = t.ResolvedDate?.ToString("MMM dd, yyyy") ?? "-";
                StripeRow(ws, row, 7);
                row++;
            }
            ws.Columns().AdjustToContents();
            ws.Column(3).Width = 35;

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }

        // ═══════════════════════════════════════════════════
        //  HELPERS
        // ═══════════════════════════════════════════════════

        private static void SummaryCard(RowDescriptor row, string label, string value, string valueColor, string bgColor)
        {
            row.RelativeItem().Border(1).BorderColor("#e5e7eb").Background(bgColor)
                .Padding(14).Column(c =>
                {
                    c.Item().Text(label).FontSize(9).FontColor("#6b7280");
                    c.Item().Text(value).Bold().FontSize(16).FontColor(valueColor);
                });
        }

        private static string StatusColor(string status) => status switch
        {
            "Paid" => "#059669",
            "Pending" => "#d97706",
            "Failed" => "#dc2626",
            "Refunded" => "#7c3aed",
            _ => "#6b7280"
        };

        private static string ShipColor(string status) => status switch
        {
            "Delivered" => "#059669",
            "Shipped" => "#4f46e5",
            "Processing" => "#2563eb",
            "Pending" => "#d97706",
            "Cancelled" => "#dc2626",
            _ => "#6b7280"
        };

        private static string PriorityColor(string p) => p switch
        {
            "Urgent" => "#dc2626",
            "High" => "#ea580c",
            "Normal" => "#2563eb",
            "Low" => "#6b7280",
            _ => "#6b7280"
        };

        private static string TicketStatusColor(string s) => s switch
        {
            "Open" => "#2563eb",
            "In Progress" => "#d97706",
            "Resolved" => "#059669",
            "Closed" => "#6b7280",
            _ => "#6b7280"
        };

        private static void ExcelHeader(IXLWorksheet ws, string title, int colSpan)
        {
            ws.Cell("A1").Value = "BookEase - " + title;
            ws.Cell("A1").Style.Font.Bold = true;
            ws.Cell("A1").Style.Font.FontSize = 16;
            ws.Cell("A1").Style.Font.FontColor = XLColor.FromHtml("#1e40af");
            ws.Range(1, 1, 1, colSpan).Merge();

            ws.Cell("A2").Value = "Generated: " + DateTime.Now.ToString("MMMM dd, yyyy hh:mm tt");
            ws.Cell("A2").Style.Font.FontSize = 10;
            ws.Cell("A2").Style.Font.FontColor = XLColor.FromHtml("#6b7280");
            ws.Range(2, 1, 2, colSpan).Merge();
        }

        private static void ExcelTableHeader(IXLWorksheet ws, int headerRow, string[] headers)
        {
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
        }

        private static void StripeRow(IXLWorksheet ws, int row, int cols)
        {
            if (row % 2 == 0)
            {
                for (int c = 1; c <= cols; c++)
                    ws.Cell(row, c).Style.Fill.BackgroundColor = XLColor.FromHtml("#fafafa");
            }
        }
    }
}
