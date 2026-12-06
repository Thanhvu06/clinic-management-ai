using System;
using System.Collections.Generic;
using System.Linq;
using ClinicManagement.Application.Common.Exceptions;

namespace ClinicManagement.Infrastructure.HealthPackages;

internal static class HealthPackageValidation
{
    private const decimal MaxPrice = 1_000_000_000m;

    public static decimal RequirePositivePrice(decimal? price)
    {
        if (price is null or < 0.01m or > MaxPrice)
            throw new BusinessException("INVALID_PACKAGE_PRICE", "Giá gói khám phải lớn hơn 0 (tối thiểu 0,01 VNĐ, tối đa 1.000.000.000 VNĐ).");

        return price.Value;
    }

    public static List<string> RequireServices(IEnumerable<string?>? services)
    {
        var cleaned = (services ?? [])
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (cleaned.Count == 0)
            throw new BusinessException("INVALID_PACKAGE_SERVICES", "Gói khám phải có ít nhất 1 dịch vụ bao gồm.");

        return cleaned;
    }
}
