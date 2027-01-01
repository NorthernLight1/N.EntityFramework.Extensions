using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace N.EntityFramework.Extensions.Test.Data;

[Table("OrdersWithComplexType")]
public class OrderWithComplexType
{
    [Key]
    public int Id { get; set; }
    public decimal Price { get; set; }
    public Address ShipFrom { get; set; }
    public Address ShipTo { get; set; }
}
