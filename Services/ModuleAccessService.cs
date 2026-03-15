using System.Text.Json;
using BookEase.Data;
using Microsoft.EntityFrameworkCore;

namespace BookEase.Services
{
    public class ModuleAccessService
    {
        public const string AccountManagement = "AccountManagement";
        public const string OrderAndBillingInquiry = "OrderAndBillingInquiry";
        public const string SupportRequests = "SupportRequests";
        public const string SelfServiceReports = "SelfServiceReports";
        public const string BillingAndInvoiceManagement = "BillingAndInvoiceManagement";

        private const string SettingsKey = "RoleModuleAccessMatrix";

        private static readonly string[] ManagedRoles = { "Admin", "Staff", "Customer" };

        public static readonly IReadOnlyDictionary<string, string> ModuleLabels = new Dictionary<string, string>
        {
            [AccountManagement] = "Account Management",
            [OrderAndBillingInquiry] = "Order and Billing Inquiry",
            [SupportRequests] = "Support Requests",
            [SelfServiceReports] = "Self-Service Reports",
            [BillingAndInvoiceManagement] = "Billing and Invoice Management"
        };

        private static readonly HashSet<string> ValidModules = ModuleLabels.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);

        private readonly ApplicationDbContext _context;

        public ModuleAccessService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<Dictionary<string, HashSet<string>>> GetMatrixAsync()
        {
            var persisted = await _context.RoleModuleAccesses
                .AsNoTracking()
                .Where(r => ManagedRoles.Contains(r.Role))
                .ToListAsync();

            if (persisted.Count > 0)
            {
                var result = BuildDefaultMatrix();
                foreach (var role in ManagedRoles)
                {
                    var enabled = persisted
                        .Where(r => string.Equals(r.Role, role, StringComparison.OrdinalIgnoreCase))
                        .Where(r => r.IsEnabled && ValidModules.Contains(r.ModuleKey))
                        .Select(r => r.ModuleKey)
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);

                    result[role] = enabled;
                }

                return result;
            }

            var setting = await _context.SystemSettings.FirstOrDefaultAsync(s => s.Key == SettingsKey);
            if (setting == null || string.IsNullOrWhiteSpace(setting.Value))
            {
                return BuildDefaultMatrix();
            }

            try
            {
                var parsed = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(setting.Value)
                    ?? new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

                var result = BuildDefaultMatrix();
                foreach (var role in ManagedRoles)
                {
                    if (!parsed.TryGetValue(role, out var modules) || modules == null)
                    {
                        continue;
                    }

                    result[role] = modules
                        .Where(m => ValidModules.Contains(m))
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);
                }

                return result;
            }
            catch
            {
                return BuildDefaultMatrix();
            }
        }

        public async Task<HashSet<string>> GetEnabledModulesAsync(string role)
        {
            if (string.Equals(role, "SuperAdmin", StringComparison.OrdinalIgnoreCase))
            {
                return ValidModules.ToHashSet(StringComparer.OrdinalIgnoreCase);
            }

            var matrix = await GetMatrixAsync();
            if (matrix.TryGetValue(role, out var modules))
            {
                return modules;
            }

            return ValidModules.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        public async Task<bool> IsModuleEnabledAsync(string role, string module)
        {
            if (string.Equals(role, "SuperAdmin", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var enabledModules = await GetEnabledModulesAsync(role);
            return enabledModules.Contains(module);
        }

        public async Task SaveMatrixAsync(Dictionary<string, HashSet<string>> matrix)
        {
            var normalized = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var role in ManagedRoles)
            {
                if (!matrix.TryGetValue(role, out var modules) || modules == null)
                {
                    normalized[role] = ValidModules.ToList();
                    continue;
                }

                normalized[role] = modules
                    .Where(m => ValidModules.Contains(m))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            var existingRows = await _context.RoleModuleAccesses
                .Where(r => ManagedRoles.Contains(r.Role))
                .ToListAsync();

            var rowMap = existingRows.ToDictionary(
                r => $"{r.Role}|{r.ModuleKey}",
                r => r,
                StringComparer.OrdinalIgnoreCase);

            foreach (var role in ManagedRoles)
            {
                var enabledSet = normalized[role].ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var module in ValidModules)
                {
                    var mapKey = $"{role}|{module}";
                    if (rowMap.TryGetValue(mapKey, out var row))
                    {
                        row.IsEnabled = enabledSet.Contains(module);
                        row.UpdatedAt = DateTime.UtcNow;
                    }
                    else
                    {
                        _context.RoleModuleAccesses.Add(new Models.RoleModuleAccess
                        {
                            Role = role,
                            ModuleKey = module,
                            IsEnabled = enabledSet.Contains(module),
                            UpdatedAt = DateTime.UtcNow
                        });
                    }
                }
            }

            var staleRows = existingRows
                .Where(r => !ValidModules.Contains(r.ModuleKey))
                .ToList();
            if (staleRows.Count > 0)
            {
                _context.RoleModuleAccesses.RemoveRange(staleRows);
            }

            // Keep legacy JSON setting updated for backward compatibility.
            var payload = JsonSerializer.Serialize(normalized);
            var existing = await _context.SystemSettings.FirstOrDefaultAsync(s => s.Key == SettingsKey);
            if (existing == null)
            {
                _context.SystemSettings.Add(new Models.SystemSetting
                {
                    Key = SettingsKey,
                    Value = payload,
                    UpdatedAt = DateTime.UtcNow
                });
            }
            else
            {
                existing.Value = payload;
                existing.UpdatedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();
        }

        private static Dictionary<string, HashSet<string>> BuildDefaultMatrix()
        {
            var defaults = ValidModules.ToHashSet(StringComparer.OrdinalIgnoreCase);
            return new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["Admin"] = defaults.ToHashSet(StringComparer.OrdinalIgnoreCase),
                ["Staff"] = defaults.ToHashSet(StringComparer.OrdinalIgnoreCase),
                ["Customer"] = defaults.ToHashSet(StringComparer.OrdinalIgnoreCase)
            };
        }
    }
}
