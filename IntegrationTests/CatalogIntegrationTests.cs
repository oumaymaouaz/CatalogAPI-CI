using System.Data.Common;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using IntegrationTests.Fixtures;
using CatalogAPI_Oumayma.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Respawn;
using Xunit;

namespace IntegrationTests
{
    public class CatalogIntegrationTests :
        IClassFixture<CustomWebApplicationFactory>, IAsyncLifetime
    {
        private readonly HttpClient _client;
        private readonly CustomWebApplicationFactory _factory;
        private DbConnection _dbConnection = default!;
        private Respawner _respawner = default!;

        public CatalogIntegrationTests(CustomWebApplicationFactory factory)
        {
            _factory = factory;
            _client = factory.CreateClient(); // Crée le client HTTP connecté au serveur de test
        }

        // Exécuté AVANT chaque test : réinitialisation des tables SQL Server
        public async Task InitializeAsync()
        {
            _dbConnection = new SqlConnection(CustomWebApplicationFactory.TestConnectionString);
            await _dbConnection.OpenAsync();

            _respawner = await Respawner.CreateAsync(_dbConnection, new RespawnerOptions
            {
                TablesToIgnore = new Respawn.Graph.Table[] {
                    "__EFMigrationsHistory"
                },
                DbAdapter = DbAdapter.SqlServer
            });

            // Nettoyage complet des tables de CatalogDB_Test
            await _respawner.ResetAsync(_dbConnection);
        }

        // Exécuté APRÈS chaque test
        public async Task DisposeAsync()
        {
            await _dbConnection.CloseAsync();
            await _dbConnection.DisposeAsync();
        }

        [Fact]
        public async Task CreateProduct_ValidPayload_InsertsInSqlServerAndReturnsCreated()
        {
            // ARRANGE
            var newProduct = new Product
            {
                Name = "Clavier Mecanique",
                Price = 129.500m
            };

            // ACT :  Appel POST HTTP réel 
            var response = await _client.PostAsJsonAsync(
                "/api/CatalogDb/create",
                newProduct);

            // ASSERT 1 : Vérification de la réponse HTTP
            //Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var responseBody = await response.Content.ReadAsStringAsync();

            Assert.True(
                response.StatusCode == HttpStatusCode.Created,
                $"Status reçu : {(int)response.StatusCode} - {response.StatusCode}\n" +
                $"Message serveur : {responseBody}"
            );

            Assert.NotNull(response.Headers.Location);

            var createdProduct =
                await response.Content.ReadFromJsonAsync<Product>();

            Assert.NotNull(createdProduct);

            Assert.True(createdProduct.Id > 0,
                "L'Id doit être généré par SQL Server.");

            Assert.Equal("Clavier Mecanique", createdProduct.Name);

            // ASSERT 2 : récupérer le produit avec GET
            var getResponse = await _client.GetAsync(
                $"/api/CatalogDb/get-by-id/{createdProduct.Id}");

            Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);

            var fetchedProduct =
                await getResponse.Content.ReadFromJsonAsync<Product>();

            Assert.NotNull(fetchedProduct);

            Assert.Equal(129.500m, fetchedProduct.Price);
        }

        [Fact]
        public async Task Product_Lifecycle_CrudFlow_Succeeds()
        {
            // 1. CREATE
            var product = new Product
            {
                Name = "Souris Pro",
                Price = 75.000m
            };

            var postResponse = await _client.PostAsJsonAsync(
                "/api/CatalogDb/create",
                product);

            //var created =
            //await postResponse.Content.ReadFromJsonAsync<Product>();
            var postBody = await postResponse.Content.ReadAsStringAsync();

            Assert.True(
                postResponse.StatusCode == HttpStatusCode.Created,
                $"POST échoué : {(int)postResponse.StatusCode} - " +
                $"{postResponse.StatusCode}\nMessage : {postBody}"
            );

            var created = await postResponse.Content.ReadFromJsonAsync<Product>();

            Assert.NotNull(created);
            Assert.NotNull(created);

            // 2. UPDATE
            created.Name = "Souris Pro V2";
            created.Price = 85.000m;

            var putResponse = await _client.PutAsJsonAsync(
                $"/api/CatalogDb/edit/{created.Id}",
                created);

            Assert.Equal(HttpStatusCode.NoContent, putResponse.StatusCode);

            // 3. READ
            var getResponse = await _client.GetAsync(
                $"/api/CatalogDb/get-by-id/{created.Id}");

            var updated =
                await getResponse.Content.ReadFromJsonAsync<Product>();

            Assert.NotNull(updated);

            Assert.Equal("Souris Pro V2", updated.Name);
            Assert.Equal(85.000m, updated.Price);

            // 4. DELETE
            var deleteResponse = await _client.DeleteAsync(
                $"/api/CatalogDb/delete/{created.Id}");

            Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

            // 5. VERIFY DELETION
            var verifyResponse = await _client.GetAsync(
                $"/api/CatalogDb/get-by-id/{created.Id}");

            Assert.Equal(HttpStatusCode.NotFound, verifyResponse.StatusCode);
        }

        [Fact]
        public async Task CreateProduct_NameExceedingMaxLength_TriggersValidationError()
        {
            // ARRANGE
            var invalidProduct = new Product
            {
                Name = "Ce nom de produit depasse largement trente caracteres",
                Price = 50.000m
            };

            // ACT
            var response = await _client.PostAsJsonAsync(
                "/api/CatalogDb/create",
                invalidProduct);

            // ASSERT
            Assert.False(response.IsSuccessStatusCode,
                "SQL Server ou le modèle aurait dû rejeter un nom de plus de 30 caractères.");
        }


        [Fact]
        public async Task FilterByPrice_ValidPriceAndOp_TranslatesToSqlAndReturnsCorrectCount()
        {
            // ARRANGE : insertion de trois produits
            await _client.PostAsJsonAsync(
                "/api/CatalogDb/create",
                new Product { Name = "Ecran 24", Price = 400m });

            await _client.PostAsJsonAsync(
                "/api/CatalogDb/create",
                new Product { Name = "Ecran 27", Price = 700m });

            await _client.PostAsJsonAsync(
                "/api/CatalogDb/create",
                new Product { Name = "Ecran 32", Price = 1200m });

            // ACT : filtrer les produits avec un prix >= 600
            var response = await _client.GetAsync(
                "/api/CatalogDb/filter-by-price?price=600&op=sup");

            // ASSERT
            response.EnsureSuccessStatusCode();

            var products =
                await response.Content.ReadFromJsonAsync<
                    System.Collections.Generic.List<Product>>();

            Assert.NotNull(products);
            Assert.Equal(2, products.Count);
        }

        [Fact]
        public async Task EditProduct_DifferentIds_ReturnsBadRequest()
        {
            // ARRANGE
            var product = new Product
            {
                Id = 2,
                Name = "Clavier modifie",
                Price = 150m
            };

            // ACT
            // URL : ID = 1
            // JSON : ID = 2
            var response = await _client.PutAsJsonAsync(
                "/api/CatalogDb/edit/1",
                product
            );

            // ASSERT
            Assert.Equal(
                HttpStatusCode.BadRequest,
                response.StatusCode
            );
        }

    }
}