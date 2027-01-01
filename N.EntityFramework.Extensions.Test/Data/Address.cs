using System.ComponentModel.DataAnnotations.Schema;

namespace N.EntityFramework.Extensions.Test.Data;

[ComplexType]
public class Address
{
    public string AddressLine1 { get; set; }
    public string City { get; set; }
    public string State { get; set; }
    public string PostalCode { get; set; }
}
