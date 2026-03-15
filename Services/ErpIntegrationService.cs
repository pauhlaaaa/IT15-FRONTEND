using BookEase.Data;
using BookEase.Models;
using Microsoft.EntityFrameworkCore;

namespace BookEase.Services
{
    public class ErpIntegrationService
    {
        private readonly ApplicationDbContext _context;
        private readonly AuditLogService _audit;

        public ErpIntegrationService(ApplicationDbContext context, AuditLogService audit)
        {
            _context = context;
            _audit = audit;
        }

        public async Task<Invoice?> EnsureInvoiceAndSyncForOrderAsync(int orderId)
        {
            var order = await _context.Orders
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.Id == orderId && o.IsActive);

            if (order == null || !string.Equals(order.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var existingInvoice = await _context.Invoices
                .FirstOrDefaultAsync(i => i.OrderId == order.Id);

            if (existingInvoice != null)
            {
                if (string.IsNullOrWhiteSpace(existingInvoice.InvoiceStatus))
                {
                    existingInvoice.InvoiceStatus = "Issued";
                    await _context.SaveChangesAsync();
                }
                return existingInvoice;
            }

            // First invoice creation for an order is the ERP sync trigger:
            // create invoice + decrement current stock based on sold items.
            if (!order.InventorySynced)
            {
                foreach (var item in order.Items)
                {
                    if (!item.BookId.HasValue) continue;

                    var book = await _context.Books.FindAsync(item.BookId.Value);
                    if (book == null) continue;

                    book.Stock = Math.Max(0, book.Stock - item.Quantity);
                }
                order.InventorySynced = true;
                order.InventoryReversed = false;
            }

            var invoice = new Invoice
            {
                OrderId = order.Id,
                InvoiceNumber = GenerateInvoiceNumber(order.Id),
                InvoiceDate = DateTime.UtcNow,
                Amount = order.TotalAmount,
                InvoiceStatus = "Issued",
                IsActive = true
            };

            _context.Invoices.Add(invoice);
            await _context.SaveChangesAsync();

            await _audit.LogAsync(
                "Create",
                "Invoices",
                $"Auto-generated invoice {invoice.InvoiceNumber} for order #{order.OrderNumber}"
            );

            return invoice;
        }

        public async Task<bool> HandleOrderCancellationAsync(int orderId, string actor = "System")
        {
            var order = await _context.Orders
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.Id == orderId);
            if (order == null) return false;

            // Cancellation is allowed only before delivery.
            if (string.Equals(order.ShippingStatus, "Delivered", StringComparison.OrdinalIgnoreCase)) return false;

            await ReverseInventoryAsync(order);

            order.ShippingStatus = "Cancelled";
            var wasPaid = string.Equals(order.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase);
            order.PaymentStatus = wasPaid ? "Refunded" : "Failed";

            var payments = await _context.Payments.Where(p => p.OrderId == order.Id && p.IsActive).ToListAsync();
            foreach (var payment in payments)
            {
                payment.PaymentStatus = wasPaid ? "Refunded" : "Failed";
            }

            var invoice = await _context.Invoices
                .Where(i => i.OrderId == order.Id && i.IsActive)
                .OrderByDescending(i => i.InvoiceDate)
                .FirstOrDefaultAsync();
            if (invoice != null)
            {
                invoice.InvoiceStatus = wasPaid ? "Refunded" : "Cancelled";
            }

            await _context.SaveChangesAsync();
            await _audit.LogAsync("Update", "Orders", $"{actor} cancelled order #{order.OrderNumber} with reverse logistics sync.");
            return true;
        }

        public async Task<bool> ApproveReturnAsync(int orderId, int? ticketId = null, string actor = "System")
        {
            var order = await _context.Orders
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.Id == orderId);
            if (order == null) return false;

            await ReverseInventoryAsync(order);

            order.ShippingStatus = "Returned";
            // Staff triggers financial reversal flow. Admin can finalize Refunded/Voided.
            if (string.Equals(order.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase))
            {
                order.PaymentStatus = "Refunded";
            }

            var invoice = await _context.Invoices
                .Where(i => i.OrderId == order.Id && i.IsActive)
                .OrderByDescending(i => i.InvoiceDate)
                .FirstOrDefaultAsync();
            if (invoice != null && !string.Equals(invoice.InvoiceStatus, "Voided", StringComparison.OrdinalIgnoreCase))
            {
                invoice.InvoiceStatus = "Refunded";
            }

            await _context.SaveChangesAsync();
            var ticketSuffix = ticketId.HasValue ? $" (ticket #{ticketId.Value})" : "";
            await _audit.LogAsync("Update", "Returns", $"{actor} approved return for order #{order.OrderNumber}{ticketSuffix}.");
            return true;
        }

        public async Task<bool> ApproveRefundAsync(int orderId, bool markVoided, string actor = "System")
        {
            var order = await _context.Orders
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.Id == orderId);
            if (order == null) return false;

            if (!order.InventoryReversed && (string.Equals(order.ShippingStatus, "Cancelled", StringComparison.OrdinalIgnoreCase) || string.Equals(order.ShippingStatus, "Returned", StringComparison.OrdinalIgnoreCase)))
            {
                await ReverseInventoryAsync(order);
            }

            order.PaymentStatus = markVoided ? "Voided" : "Refunded";

            var payments = await _context.Payments.Where(p => p.OrderId == order.Id && p.IsActive).ToListAsync();
            foreach (var payment in payments)
            {
                payment.PaymentStatus = "Refunded";
            }

            var invoice = await _context.Invoices
                .Where(i => i.OrderId == order.Id && i.IsActive)
                .OrderByDescending(i => i.InvoiceDate)
                .FirstOrDefaultAsync();
            if (invoice != null)
            {
                invoice.InvoiceStatus = markVoided ? "Voided" : "Refunded";
            }

            await _context.SaveChangesAsync();
            await _audit.LogAsync("Update", "Billing", $"{actor} approved {(markVoided ? "void" : "refund")} for order #{order.OrderNumber}.");
            return true;
        }

        public async Task<bool> ApproveDamageRefundAsync(int orderId, int ticketId, string actor = "System")
        {
            var order = await _context.Orders
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.Id == orderId);
            if (order == null) return false;

            var ticket = await _context.SupportRequests.FirstOrDefaultAsync(t => t.Id == ticketId && t.IsActive);
            if (ticket == null) return false;

            // Damage claims are written off, never returned to sellable stock.
            foreach (var item in order.Items)
            {
                var resolvedBookId = await ResolveBookIdForOrderItemAsync(item);
                if (!item.BookId.HasValue && resolvedBookId.HasValue)
                {
                    item.BookId = resolvedBookId.Value;
                }

                var unitPrice = item.Quantity > 0 ? (item.Subtotal / item.Quantity) : item.Subtotal;
                var alreadyLogged = await _context.DamagedInventory.AnyAsync(d =>
                    d.OrderId == order.Id &&
                    d.TicketId == ticketId &&
                    d.OrderItemId == item.Id &&
                    d.IsActive);
                if (alreadyLogged) continue;

                _context.DamagedInventory.Add(new DamagedInventory
                {
                    OrderId = order.Id,
                    OrderItemId = item.Id,
                    BookId = resolvedBookId,
                    TicketId = ticketId,
                    BookTitle = item.BookTitle,
                    Quantity = item.Quantity,
                    UnitPrice = unitPrice,
                    Reason = "Damaged Goods",
                    LoggedAt = DateTime.UtcNow,
                    IsActive = true
                });
            }

            order.ShippingStatus = "Returned";
            order.PaymentStatus = "Refunded";

            var payments = await _context.Payments.Where(p => p.OrderId == order.Id && p.IsActive).ToListAsync();
            foreach (var payment in payments)
            {
                payment.PaymentStatus = "Refunded";
            }

            var invoice = await _context.Invoices
                .Where(i => i.OrderId == order.Id && i.IsActive)
                .OrderByDescending(i => i.InvoiceDate)
                .FirstOrDefaultAsync();
            if (invoice != null)
            {
                invoice.InvoiceStatus = "Refunded";
            }

            ticket.Status = "Closed";
            ticket.IsViewed = true;
            ticket.ResolvedDate = DateTime.UtcNow;
            ticket.StaffReply = "Damage claim approved. Refund has been issued and inventory was written off as damaged.";

            await _context.SaveChangesAsync();
            await _audit.LogAsync("Update", "DamageRefund", $"{actor} approved damage refund for order #{order.OrderNumber} (ticket #{ticketId}).");
            return true;
        }

        private async Task<int?> ResolveBookIdForOrderItemAsync(OrderItem item)
        {
            if (item.BookId.HasValue)
            {
                return item.BookId.Value;
            }

            var normalizedTitle = (item.BookTitle ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(normalizedTitle))
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(item.ImageUrl))
            {
                var byImage = await _context.Books
                    .Where(b => b.ImageUrl == item.ImageUrl)
                    .OrderByDescending(b => b.IsActive)
                    .ThenByDescending(b => b.PublishedDate)
                    .Select(b => (int?)b.Id)
                    .FirstOrDefaultAsync();

                if (byImage.HasValue)
                {
                    return byImage.Value;
                }
            }

            var lowerTitle = normalizedTitle.ToLower();
            var byExactTitle = await _context.Books
                .Where(b => (b.Title ?? string.Empty).Trim().ToLower() == lowerTitle)
                .OrderByDescending(b => b.IsActive)
                .ThenByDescending(b => b.PublishedDate)
                .Select(b => (int?)b.Id)
                .FirstOrDefaultAsync();

            if (byExactTitle.HasValue)
            {
                return byExactTitle.Value;
            }

            var byContainsTitle = await _context.Books
                .Where(b => (b.Title ?? string.Empty).ToLower().Contains(lowerTitle))
                .OrderByDescending(b => b.IsActive)
                .ThenByDescending(b => b.PublishedDate)
                .Select(b => (int?)b.Id)
                .FirstOrDefaultAsync();

            return byContainsTitle;
        }

        private async Task ReverseInventoryAsync(Order order)
        {
            if (order.InventoryReversed) return;

            foreach (var item in order.Items)
            {
                if (!item.BookId.HasValue) continue;
                var book = await _context.Books.FindAsync(item.BookId.Value);
                if (book == null) continue;
                book.Stock += item.Quantity;
            }

            order.InventoryReversed = true;
            order.InventorySynced = true;
        }

        private static string GenerateInvoiceNumber(int orderId)
        {
            return $"INV-{DateTime.UtcNow:yyyyMMddHHmmss}-{orderId:D4}";
        }
    }
}
