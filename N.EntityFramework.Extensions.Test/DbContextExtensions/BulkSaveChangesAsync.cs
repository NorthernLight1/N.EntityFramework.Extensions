using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using N.EntityFramework.Extensions.Test.Data;

namespace N.EntityFramework.Extensions.Test.DbContextExtensions;

[TestClass]
public class BulkSaveChangesAsync : DbContextExtensionsBase
{
    [TestMethod]
    public async Task With_All_Changes()
    {
        var dbContext = SetupDbContext(true);
        var totalCount = dbContext.Orders.Count();

        //Add new orders
        var ordersToAdd = new List<Order>();
        for (int i = 0; i < 2000; i++)
        {
            ordersToAdd.Add(new Order { Id = -i, Price = 10.57M });
        }
        dbContext.Orders.AddRange(ordersToAdd);

        //Delete orders
        var ordersToDelete = dbContext.Orders.Where(o => o.Price <= 5).ToList();
        dbContext.Orders.RemoveRange(ordersToDelete);

        //Update existing orders
        var ordersToUpdate = dbContext.Orders.Where(o => o.Price > 5 && o.Price <= 10).ToList();
        foreach (var orderToUpdate in ordersToUpdate)
        {
            orderToUpdate.Price = 99M;
        }


        int rowsAffected = await dbContext.BulkSaveChangesAsync();
        int ordersAddedCount = dbContext.Orders.Where(o => o.Price == 10.57M).Count();
        int ordersDeletedCount = dbContext.Orders.Where(o => o.Price <= 5).Count();
        int ordersUpdatedCount = dbContext.Orders.Where(o => o.Price == 99M).Count();

        Assert.IsTrue(rowsAffected == ordersToAdd.Count + ordersToDelete.Count + ordersToUpdate.Count, "The number of rows affected must equal the sum of entities added, deleted and updated");
        Assert.IsTrue(ordersAddedCount == ordersToAdd.Count(), "The number of orders to add did not match what was expected.");
        Assert.IsTrue(ordersDeletedCount == 0, "The number of orders that was deleted did not match what was expected.");
        Assert.IsTrue(ordersUpdatedCount == ordersToUpdate.Count(), "The number of orders that was updated did not match what was expected.");
    }
    [TestMethod]
    public async Task With_Add_Changes()
    {
        var dbContext = SetupDbContext(true);
        var oldTotalCount = dbContext.Orders.Where(o => o.Price == 10.57M).Count();

        var ordersToAdd = new List<Order>();
        for (int i = 0; i < 2000; i++)
        {
            ordersToAdd.Add(new Order { Id = -i, Price = 10.57M });
        }
        dbContext.Orders.AddRange(ordersToAdd);

        int rowsAffected = await dbContext.BulkSaveChangesAsync();
        int newTotalCount = dbContext.Orders.Where(o => o.Price == 10.57M).Count();

        Assert.IsTrue(rowsAffected == ordersToAdd.Count, "The number of rows affected must equal the sum of entities added, deleted and updated");
        Assert.IsTrue(oldTotalCount + ordersToAdd.Count == newTotalCount, "The number of orders to add did not match what was expected.");
    }
    [TestMethod]
    public async Task With_Delete_Changes()
    {
        var dbContext = SetupDbContext(true);
        var oldTotalCount = dbContext.Orders.Where(o => o.Price <= 5).Count();

        //Delete orders
        var ordersToDelete = dbContext.Orders.Where(o => o.Price <= 5).ToList();
        dbContext.Orders.RemoveRange(ordersToDelete);

        int rowsAffected = await dbContext.BulkSaveChangesAsync();
        int newTotalCount = dbContext.Orders.Where(o => o.Price <= 5).Count();

        Assert.IsTrue(rowsAffected == ordersToDelete.Count, "The number of rows affected must equal the sum of entities added, deleted and updated");
        Assert.IsTrue(oldTotalCount - ordersToDelete.Count == newTotalCount, "The number of orders to add did not match what was expected.");
    }
    [TestMethod]
    public async Task With_Update_Changes()
    {
        var dbContext = SetupDbContext(true);
        var oldTotalCount = dbContext.Orders.Where(o => o.Price <= 10).Count();

        //Update existing orders
        var ordersToUpdate = dbContext.Orders.Where(o => o.Price <= 10).ToList();
        foreach (var orderToUpdate in ordersToUpdate)
        {
            orderToUpdate.Price = 99M;
        }

        int rowsAffected = await dbContext.BulkSaveChangesAsync();
        int newTotalCount = dbContext.Orders.Where(o => o.Price <= 10).Count();
        int expectedCount = dbContext.Orders.Where(o => o.Price == 99M).Count();

        Assert.IsTrue(rowsAffected == ordersToUpdate.Count, "The number of rows affected must equal the sum of entities added, deleted and updated");
        Assert.IsTrue(oldTotalCount - ordersToUpdate.Count == newTotalCount, "The number of orders to add did not match what was expected.");
    }
    [TestMethod]
    public async Task With_Inheritance_Tpc()
    {
        var dbContext = SetupDbContext(true, PopulateDataMode.Tpc);
        //Delete Customers
        var customersToDelete = dbContext.TpcPeople.OfType<TpcCustomer>().Where(o => o.Id <= 1000);
        int expectedRowsDeleted = customersToDelete.Count();
        dbContext.TpcPeople.RemoveRange(customersToDelete);
        //Update Customers
        var customersToUpdate = dbContext.TpcPeople.OfType<TpcCustomer>().Where(o => o.Id > 1000 && o.Id <= 1500);
        int expectedRowsUpdated = customersToUpdate.Count();
        foreach (var customerToUpdate in customersToUpdate)
        {
            customerToUpdate.FirstName = "CustomerUpdated";
        }
        //Add New Customers
        long maxId = dbContext.TpcPeople.OfType<TpcCustomer>().Max(o => o.Id);
        int expectedRowsAdded = 3000;
        for (long i = maxId + 1; i <= maxId + expectedRowsAdded; i++)
        {
            dbContext.TpcPeople.Add(new TpcCustomer
            {
                Id = i,
                FirstName = string.Format("John_{0}", i),
                LastName = string.Format("Smith_{0}", i),
                Email = string.Format("john.smith{0}@domain.com", i),
                AddedDate = DateTime.UtcNow
            });
        }
        int rowsAffected = await dbContext.BulkSaveChangesAsync();
        int rowsAfterDelete = customersToDelete.Count();
        int rowsUpdated = customersToUpdate.Where(o => o.FirstName == "CustomerUpdated").Count();
        int rowsAdded = dbContext.TpcPeople.OfType<TpcCustomer>().Where(o => o.Id > maxId).Count();
        int expectedRowsAffected = expectedRowsDeleted + expectedRowsUpdated + expectedRowsAdded;

        Assert.IsTrue(rowsAfterDelete == 0, "The number of rows deleted not not match what was expected.");
        Assert.IsTrue(rowsUpdated == expectedRowsUpdated, "The number of rows updated not not match what was expected.");
        Assert.IsTrue(rowsAdded == expectedRowsAdded, "The number of rows added not not match what was expected.");
        Assert.IsTrue(rowsAffected == expectedRowsAffected, "The new count minus the old count should match the number of rows inserted.");
    }
    [TestMethod]
    public async Task With_Inheritance_Tph()
    {
        var dbContext = SetupDbContext(true, PopulateDataMode.Tph);
        //Delete Customers
        var customersToDelete = dbContext.TphCustomers.Where(o => o.Id <= 1000);
        int expectedRowsDeleted = customersToDelete.Count();
        dbContext.TphCustomers.RemoveRange(customersToDelete);
        //Update Customers
        var customersToUpdate = dbContext.TphCustomers.Where(o => o.Id > 1000 && o.Id <= 1500);
        int expectedRowsUpdated = customersToUpdate.Count();
        foreach (var customerToUpdate in customersToUpdate)
        {
            customerToUpdate.FirstName = "CustomerUpdated";
        }
        //Add New Customers
        long maxId = dbContext.TphPeople.Max(o => o.Id);
        int expectedRowsAdded = 3000;
        for (long i = maxId + 1; i <= maxId + expectedRowsAdded; i++)
        {
            dbContext.TphCustomers.Add(new TphCustomer
            {
                Id = i,
                FirstName = string.Format("John_{0}", i),
                LastName = string.Format("Smith_{0}", i),
                Email = string.Format("john.smith{0}@domain.com", i),
                AddedDate = DateTime.UtcNow
            });
        }
        int rowsAffected = await dbContext.BulkSaveChangesAsync();
        int rowsAfterDelete = customersToDelete.Count();
        int rowsUpdated = customersToUpdate.Where(o => o.FirstName == "CustomerUpdated").Count();
        int rowsAdded = dbContext.TphCustomers.Where(o => o.Id > maxId).Count();
        int expectedRowsAffected = expectedRowsDeleted + expectedRowsUpdated + expectedRowsAdded;

        Assert.IsTrue(expectedRowsDeleted > 0, "The expected number of rows to delete must be greater than zero.");
        Assert.IsTrue(rowsAfterDelete == 0, "The number of rows deleted not not match what was expected.");
        Assert.IsTrue(rowsUpdated == expectedRowsUpdated, "The number of rows updated not not match what was expected.");
        Assert.IsTrue(rowsAdded == expectedRowsAdded, "The number of rows added not not match what was expected.");
        Assert.IsTrue(rowsAffected == expectedRowsAffected, "The new count minus the old count should match the number of rows inserted.");
    }
    [TestMethod]
    public async Task With_Proxy_Type()
    {
        var dbContext = SetupDbContext(false);
        int oldTotalCount = dbContext.Products.Where(o => o.Price == 10.57M).Count();

        var productsToAdd = new List<Product>();
        for (int i = 0; i < 2000; i++)
        {
            var product = dbContext.Products.Create();
            product.Id = (-i).ToString();
            product.Price = 10.57M;
            productsToAdd.Add(product);
        }

        dbContext.Products.AddRange(productsToAdd);
        int rowsAffected = await dbContext.BulkSaveChangesAsync();
        int newTotalCount = dbContext.Products.Where(o => o.Price == 10.57M).Count();

        Assert.IsTrue(rowsAffected == productsToAdd.Count, "The number of rows affected must equal the sum of entities added, deleted and updated");
        Assert.IsTrue(oldTotalCount + productsToAdd.Count == newTotalCount, "The number of orders to add did not match what was expected.");
    }
    [TestMethod]
    public async Task With_Trigger()
    {
        var dbContext = SetupDbContext(true);
        var oldTotalCount = dbContext.Orders.Where(o => o.Price == 10.57M).Count();

        var productsToAdd = new List<ProductWithTrigger>();
        for (int i = 0; i < 2000; i++)
        {
            productsToAdd.Add(new ProductWithTrigger { Id = i.ToString(), Price = 10.57M });
        }
        dbContext.ProductsWithTrigger.AddRange(productsToAdd);

        int rowsAffected = await dbContext.BulkSaveChangesAsync(autoMapOutput: true);
        int newTotalCount = dbContext.ProductsWithTrigger.Where(o => o.Price == 10.57M).Count();

        Assert.IsTrue(rowsAffected == productsToAdd.Count, "The number of rows affected must equal the sum of entities added, deleted and updated");
        Assert.IsTrue(oldTotalCount + productsToAdd.Count == newTotalCount, "The number of products to add did not match what was expected.");
        Assert.IsTrue(productsToAdd.All(o => o.RowVersion != null && o.RowVersion.Length > 0), "AutoMapOutput must populate computed RowVersion even when the table has triggers");
    }
    [TestMethod]
    public async Task With_Complex_Type()
    {
        var dbContext = SetupDbContext(false);
        var ordersToAdd = new List<OrderWithComplexType>();
        for (int i = 1; i <= 25; i++)
        {
            ordersToAdd.Add(new OrderWithComplexType
            {
                Price = 10.57M,
                ShipFrom = new Address { AddressLine1 = $"123 Main St, {i}", City = "Atlanta", State = "GA", PostalCode = "30303" },
                ShipTo = new Address { AddressLine1 = $"456 Oak St, {i}", City = "Boston", State = "MA", PostalCode = "02108" }
            });
        }
        dbContext.OrdersWithComplexType.AddRange(ordersToAdd);
        int rowsAffected = await dbContext.BulkSaveChangesAsync();
        var saved = dbContext.OrdersWithComplexType.OrderBy(o => o.Id).ToList();

        Assert.IsTrue(rowsAffected == ordersToAdd.Count, "The number of rows affected must equal the number of complex type entities added");
        Assert.IsTrue(saved.Count == ordersToAdd.Count, "All complex type orders must be persisted");
        Assert.AreEqual("Atlanta", saved.First().ShipFrom.City);
        Assert.AreEqual("Boston", saved.First().ShipTo.City);
        Assert.AreEqual("123 Main St, 1", saved.First().ShipFrom.AddressLine1);
        Assert.AreEqual("456 Oak St, 1", saved.First().ShipTo.AddressLine1);
    }
    [TestMethod]
    public async Task With_Failed_Group_Rolls_Back()
    {
        var dbContext = SetupDbContext(true);
        int orderCountBefore = dbContext.Orders.Count();
        dbContext.Orders.Add(new Order { Price = 77.77M });
        dbContext.Products.Add(new Product { Id = "0", Price = 1M });

        bool threw = false;
        try
        {
            await dbContext.BulkSaveChangesAsync();
        }
        catch
        {
            threw = true;
        }

        int leakedOrders = dbContext.Orders.Count(o => o.Price == 77.77M);
        Assert.IsTrue(threw, "Inserting a duplicate product Id must fail");
        Assert.AreEqual(0, leakedOrders, "Orders inserted before the failing product group must roll back");
        Assert.AreEqual(orderCountBefore, dbContext.Orders.Count());
    }
}