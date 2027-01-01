using System;
using System.Data.Entity;

namespace N.EntityFramework.Extensions.Test.Data;

public class TestDbContext : DbContext
{
    private static readonly string _connectionString =
        Environment.GetEnvironmentVariable("EF_TEST_CONNECTION_STRING")
        ?? @"Data Source=(LocalDb)\MSSQLLocalDB;Initial Catalog=N.EntityFramework.Extensions.Test;Integrated Security=True;MultipleActiveResultSets=True";
    public virtual DbSet<Order> Orders { get; set; }
    public virtual DbSet<Product> Products { get; set; }
    public virtual DbSet<ProductCategory> ProductCategories { get; set; }
    public virtual DbSet<ProductWithComplexKey> ProductsWithComplexKey { get; set; }
    public virtual DbSet<ProductWithTrigger> ProductsWithTrigger { get; set; }
    public virtual DbSet<ProductWithCustomSchema> ProductsWithCustomSchema { get; set; }
    public virtual DbSet<OrderWithComplexType> OrdersWithComplexType { get; set; }
    public virtual DbSet<TpcPerson> TpcPeople { get; set; }
    public virtual DbSet<TphPerson> TphPeople { get; set; }
    public virtual DbSet<TphCustomer> TphCustomers { get; set; }
    public virtual DbSet<TphVendor> TphVendors { get; set; }

    public TestDbContext() : base(_connectionString)
    {
        Database.SetInitializer(new MigrateDatabaseToLatestVersion<TestDbContext, TestDbConfiguration>());
    }
    protected override void OnModelCreating(DbModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ProductWithCustomSchema>().ToTable(nameof(ProductsWithCustomSchema), "top");

        modelBuilder.ComplexType<Address>();
        modelBuilder.Entity<OrderWithComplexType>()
            .Property(o => o.Price).HasPrecision(8, 2);
        modelBuilder.Entity<OrderWithComplexType>()
            .Property(o => o.ShipFrom.AddressLine1).HasColumnName("ShipFromAddress");
        modelBuilder.Entity<OrderWithComplexType>()
            .Property(o => o.ShipFrom.City).HasColumnName("ShipFromCity");
        modelBuilder.Entity<OrderWithComplexType>()
            .Property(o => o.ShipFrom.State).HasColumnName("ShipFromState");
        modelBuilder.Entity<OrderWithComplexType>()
            .Property(o => o.ShipFrom.PostalCode).HasColumnName("ShipFromPostalCode");
        modelBuilder.Entity<OrderWithComplexType>()
            .Property(o => o.ShipTo.AddressLine1).HasColumnName("ShipToAddress");
        modelBuilder.Entity<OrderWithComplexType>()
            .Property(o => o.ShipTo.City).HasColumnName("ShipToCity");
        modelBuilder.Entity<OrderWithComplexType>()
            .Property(o => o.ShipTo.State).HasColumnName("ShipToState");
        modelBuilder.Entity<OrderWithComplexType>()
            .Property(o => o.ShipTo.PostalCode).HasColumnName("ShipToPostalCode");

        modelBuilder.Entity<Order>()
                   .Property(s => s.Price).HasPrecision(8, 2);
        //modelBuilder.Entity<Order>()
        //           .Property(s => s.DbAddedDateTime)
        //           .HasDatabaseGeneratedOption(System.ComponentModel.DataAnnotations.Schema.DatabaseGeneratedOption.Computed);
        modelBuilder.Entity<TpcCustomer>().Map(m =>
        {
            m.MapInheritedProperties();
            m.ToTable("TpcCustomer");
        });
        modelBuilder.Entity<TpcVendor>().Map(m =>
        {
            m.MapInheritedProperties();
            m.ToTable("TpcVendor");
        });
        base.OnModelCreating(modelBuilder);
    }
}