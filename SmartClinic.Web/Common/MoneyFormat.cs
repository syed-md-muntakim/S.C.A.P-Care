using System.Globalization;

namespace SmartClinic.Web.Common;

public static class MoneyFormat
{
    /// <summary>1250 -> "BDT 1,250.00"</summary>
    public static string Money(this decimal amount) => "BDT " + amount.ToString("N2", CultureInfo.InvariantCulture);
}
