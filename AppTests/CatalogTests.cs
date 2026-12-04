
using System;
using System.Collections.Generic;
using System.Text;
using CatalogAPI_Oumayma.Controllers;
using CatalogAPI_Oumayma.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AppTests
{
    public class CatalogTests
    {
        private readonly CatalogController _controller;
        public CatalogTests()
        {
            _controller = new CatalogController();
        }
        [Fact]
        public void CreateProduct_ValidProduct_ReturnsOkAndAssignsId()
        {
            var product = new Product
            {
                Name = "Clavier",
                Price = 80
            };

            var result = _controller.CreateProduct(product);

            var okResult = Assert.IsType<OkObjectResult>(result);
            var createdProduct =
                Assert.IsType<Product>(okResult.Value);

            Assert.Equal(1, createdProduct.Id);
            Assert.Equal("Clavier", createdProduct.Name);
            Assert.Equal(80, createdProduct.Price);
        }
        [Fact]
        public void GetAllProducts_AfterCreatingProducts_ReturnsAllProducts()
        {
            _controller.CreateProduct(new Product
            {
                Name = "Clavier",
                Price = 80
            });

            _controller.CreateProduct(new Product
            {
                Name = "Souris",
                Price = 40
            });

            var result = _controller.GetAllProducts();
            var okResult = Assert.IsType<OkObjectResult>(result);
            var products =
                Assert.IsAssignableFrom<IEnumerable<Product>>(
                    okResult.Value);

            Assert.Equal(2, products.Count());
        }

        [Fact]
        public void GetProductById_ExistingId_ReturnsProduct()
        {
            var product = new Product
            {
                Name = "Ecran",
                Price = 500m
            };

            _controller.CreateProduct(product);

            var result = _controller.GetProductById(1);

            var okResult = Assert.IsType<OkObjectResult>(result);
            var returnedProduct =
                Assert.IsType<Product>(okResult.Value);

            Assert.Equal(1, returnedProduct.Id);
            Assert.Equal("Ecran", returnedProduct.Name);
        }
        [Fact]
        public void GetProductById_NonExistingId_ReturnsNotFound()
        {
            // Act 
            var result = _controller.GetProductById(999);

            // Assert 
            Assert.IsType<NotFoundResult>(result);
        }

        private CatalogDbContext GetDbContext()
        {
            var options = new DbContextOptionsBuilder<CatalogDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            return new CatalogDbContext(options);

        }

        [Fact]
        public async Task GetProducts_WhenDataExists_ReturnsAllProducts()
        {
            var context = GetDbContext();
            context.Products.AddRange(
                new Product { Name = "Table", Price = 100 },
                new Product { Name = "Chair", Price = 50 }
            );
            context.SaveChanges();

            var controller = new CatalogDbController(context);

            var result = await controller.GetAllProducts();

            var productsList = Assert.IsType<List<Product>>(result.Value);
            Assert.Equal(2, productsList.Count);
        }
        [Fact]
        public async Task GetProduct_ExistingId_ReturnsProduct()
        {
            var context = GetDbContext();
            var prod = new Product { Id = 1, Name = "TV", Price = 1500 };
            context.Products.Add(prod);
            context.SaveChanges();

            var controller = new CatalogDbController(context);

            var result = await controller.GetProductById(1);

            Assert.NotNull(result.Value);
            Assert.Equal("TV", result.Value.Name);
        }

        [Fact]
        public async Task GetProduct_NonExistingId_ReturnsNotFound()
        {
            var context = GetDbContext();
            var controller = new CatalogDbController(context);

            var result = await controller.GetProductById(99);

            Assert.Null(result.Value);
            Assert.IsType<NotFoundResult>(result.Result);
        }

        [Fact]
        public async Task PostProduct_ValidData_CreatesProduct()
        {
            var context = GetDbContext();
            var controller = new CatalogDbController(context);

            var prod = new Product { Name = "Laptop", Price = 2000 };

            var result = await controller.CreateProduct(prod);

            var createdResult = Assert.IsType<CreatedAtActionResult>(result.Result);
            var createdProduct = Assert.IsType<Product>(createdResult.Value);

            Assert.Equal("Laptop", createdProduct.Name);
            Assert.Equal(1, context.Products.Count());
        }
        [Fact]
        public async Task EditProduct_ValidProduct_ReturnsDone()
        {
            var context = GetDbContext();
            var product = new Product { Id = 1, Name = "TV", Price = 1500 };

            context.Products.Add(product);
            await context.SaveChangesAsync();

            context.Entry(context.Products.Local.First(p => p.Id == 1)).State =
                    EntityState.Detached;


            var controller = new CatalogDbController(context);

            var updatedProduct = new Product { Id = 1, Name = "Smart TV", Price = 1800 };


            var result = await controller.EditProduct(1, updatedProduct);

            Assert.IsType<NoContentResult>(result);

            var productInDb = await context.Products.FindAsync(1);

            Assert.NotNull(productInDb);
            Assert.Equal("Smart TV", productInDb.Name);
            Assert.Equal(1800, productInDb.Price);
        }
        [Fact]
        public async Task EditProduct_IdMismatch_ReturnsBadRequest()
        {
            var context = GetDbContext();
            var controller = new CatalogDbController(context);

            var product = new Product { Id = 2, Name = "Smart TV", Price = 1800 };

            var result = await controller.EditProduct(1, product);

            Assert.IsType<BadRequestResult>(result);
        }
        [Theory]
        [InlineData(1, true)]   // Produit existant 
        [InlineData(99, false)] // Produit inexistant 
        public async Task DeleteProduct_ReturnsExpectedResult(int id, bool exists)
        {
            var context = GetDbContext();
            if (exists)
            {
                context.Products.Add(new Product { Id = 1, Name = "TV", Price = 1500 });
                await context.SaveChangesAsync();
            }
            var controller = new CatalogDbController(context);
            var result = await controller.DeleteProduct(id);

            if (exists)
            {
                Assert.IsType<NoContentResult>(result);
                var deletedProduct = await context.Products.FindAsync(id);
                Assert.Null(deletedProduct);
            }
            else
            {
                Assert.IsType<NotFoundResult>(result);
            }
        }
        [Theory]
        [InlineData("sup", 1000, 2)] // 2 produits >= 1000 
        [InlineData("inf", 1000, 3)] // 3 produits <= 1000 
        public async Task FilterByPrice_ValidOperator_ReturnsExpectedProducts(
string op, decimal price, int expectedCount)
        {
            var context = GetDbContext();

            context.Products.AddRange(
                new Product { Id = 1, Name = "Souris", Price = 50 },
                new Product { Id = 2, Name = "Clavier", Price = 100 },
                new Product { Id = 3, Name = "Ecran", Price = 1000 },
                new Product { Id = 4, Name = "TV", Price = 1500 }
            );

            await context.SaveChangesAsync();

            var controller = new CatalogDbController(context);

            var result = await controller.FilterByPrice(price, op);

            var okResult = Assert.IsType<OkObjectResult>(result.Result);
            var products = Assert.IsType<List<Product>>(okResult.Value);
            Assert.Equal(expectedCount, products.Count);
        }

        /*[Theory]
[InlineData(1, true)]   // Produit existant
[InlineData(99, false)] // Produit inexistant
public async Task GetProductById_ReturnsExpectedResult(int id, bool exists)
{
    var context = GetDbContext();

    if (exists)
    {
        context.Products.Add(
            new Product { Id = 1, Name = "TV", Price = 1500 }
        );

        await context.SaveChangesAsync();
    }

    var controller = new CatalogDbController(context);

    var result = await controller.GetProductById(id);

    if (exists)
    {
        Assert.NotNull(result.Value);
        Assert.Equal("TV", result.Value.Name);
    }
    else
    {
        Assert.Null(result.Value);
        Assert.IsType<NotFoundResult>(result.Result);
    }
}*/
    }

}
