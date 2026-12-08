using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextGateway.Infrastructure.Persistence.DatabaseSeeders;
using Moq;

namespace ModelContextGateway.Tests
{
    public class DummyEmbeddingService : IEmbeddingService
    {
        public bool IsConfigured => false;
        public Task<float[]> GetEmbeddingAsync(string text) => Task.FromResult(new float[384]);
        public Task<List<float[]>> GetEmbeddingsAsync(List<string> texts) => Task.FromResult(new List<float[]> { new float[384] });
        public double CosineSimilarity(float[] vectorA, float[] vectorB) => 1.0;
        public void ReloadSettings(RouterSettings settings) { }
    }

    public class SeederAndDiscoveryTests : IDisposable
    {
        private readonly SqliteConnection _connection;

        public SeederAndDiscoveryTests()
        {
            _connection = new SqliteConnection("Data Source=InMemorySeederDb;Mode=Memory;Cache=Shared");
            _connection.Open();
        }

        public void Dispose()
        {
            _connection.Dispose();
        }

        private (IServiceProvider sp, IDbConnectionFactory factory) CreateServiceProvider()
        {
            var mockFactory = new Mock<IDbConnectionFactory>();
            mockFactory.Setup(f => f.CreateConnection()).Returns(_connection);
            mockFactory.Setup(f => f.ProviderName).Returns("sqlite");

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IDbConnectionFactory>(mockFactory.Object);

            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                { "DB_ENCRYPTION_KEY", "TestSecretKey1234567890123456789012" }
            }).Build();
            services.AddSingleton<IConfiguration>(config);

            return (services.BuildServiceProvider(), mockFactory.Object);
        }

        [Fact]
        [Requirement("DB-SEEDER-ROUTER-DEFAULT-DATA", "DB", RequirementType.Positive, "DatabaseSeeder initializes default router tables and settings without seeding hardcoded homelab servers.")]
        public void DatabaseSeeder_SeedsDefaultData_Successfully()
        {
            using var freshConn = new SqliteConnection("Data Source=FreshSeederDb;Mode=Memory;Cache=Shared");
            freshConn.Open();

            var mockFactory = new Mock<IDbConnectionFactory>();
            mockFactory.Setup(f => f.CreateConnection()).Returns(() => new SqliteConnection("Data Source=FreshSeederDb;Mode=Memory;Cache=Shared"));
            mockFactory.Setup(f => f.ProviderName).Returns("sqlite");

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IDbConnectionFactory>(mockFactory.Object);

            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                { "DB_ENCRYPTION_KEY", "TestSecretKey1234567890123456789012" }
            }).Build();
            services.AddSingleton<IConfiguration>(config);
            var sp = services.BuildServiceProvider();

            DatabaseSeederService.SeedDatabase(sp, config);

            var settingsCount = freshConn.QuerySingle<int>("SELECT COUNT(*) FROM Settings");
            var serversCount = freshConn.QuerySingle<int>("SELECT COUNT(*) FROM Servers");
            Assert.True(settingsCount > 0);
            Assert.Equal(0, serversCount);
        }

        [Fact]
        [Requirement("DB-SEEDER-CUSTOM-SERVERS-PERSIST", "DB", RequirementType.Positive, "CatalogDatabaseSeeder persists all McpServer fields from custom_servers.json via IServerRepository and preserves model defaults when omitted.")]
        public async Task CatalogDatabaseSeeder_LoadsCustomServers_PersistsAllFieldsAndDefaults()
        {
            var dbName = $"CustomServersPersist_{Guid.NewGuid():N}";
            using var anchorConn = new SqliteConnection($"Data Source={dbName};Mode=Memory;Cache=Shared");
            anchorConn.Open();
            DatabaseInitializer.InitializeDatabase(anchorConn);

            var mockFactory = new Mock<IDbConnectionFactory>();
            mockFactory.Setup(f => f.CreateConnection()).Returns(() => new SqliteConnection($"Data Source={dbName};Mode=Memory;Cache=Shared"));
            mockFactory.Setup(f => f.ProviderName).Returns("sqlite");
            var serverRepo = new DatabaseRepository(mockFactory.Object);

            var tempFile = Path.Combine(Path.GetTempPath(), $"custom_servers_{Guid.NewGuid():N}.json");
            try
            {
                await File.WriteAllTextAsync(tempFile, """
                [
                  {
                    "id": "full-server",
                    "alias": "full_alias",
                    "displayName": "Full Server",
                    "url": "http://full-server:8080/mcp",
                    "enabled": false,
                    "hidden": true,
                    "type": "http",
                    "categories": ["infrastructure", "ops"],
                    "secretProvider": "Vault",
                    "secretItemKey": "vault-key",
                    "secretMount": "kv",
                    "secretPath": "secret/data/mcp/full",
                    "secretField": "api_token",
                    "authShape": "custom-header",
                    "customHeaderName": "X-Custom-Token",
                    "apiKey": "inline-key",
                    "headersJson": "{\"X-Env\":\"prod\"}",
                    "allowPassThroughAuth": true,
                    "dynamicAuthPrompt": "Provide your token",
                    "enableOAuth3Lo": true,
                    "oauthClientId": "cid-123",
                    "oauthClientSecret": "csec-456",
                    "oauthAuthorizationUrl": "https://idp.example/auth",
                    "oauthTokenUrl": "https://idp.example/token",
                    "oauthScopes": "openid profile",
                    "oauthRedirectUri": "https://mcg.example/cb",
                    "healthCheckMode": "root",
                    "requestTimeoutSeconds": 45,
                    "maxConcurrentRequests": 3,
                    "concurrencyKeyField": "session_id"
                  },
                  {
                    "id": "minimal-server",
                    "displayName": "Minimal Server",
                    "url": "http://minimal:8080/sse"
                  }
                ]
                """);

                CatalogDatabaseSeeder.SeedCatalogServers(serverRepo, NullLogger.Instance, null, tempFile);

                var full = await serverRepo.GetServerByIdAsync("full-server");
                Assert.NotNull(full);
                Assert.Equal("full_alias", full!.Alias);
                Assert.Equal("Full Server", full.DisplayName);
                Assert.Equal("http://full-server:8080/mcp", full.Url);
                Assert.False(full.Enabled);
                Assert.True(full.Hidden);
                Assert.Equal("http", full.Type);
                Assert.Equal(new List<string> { "infrastructure", "ops" }, full.Categories);
                Assert.Equal("Vault", full.SecretProvider);
                Assert.Equal("vault-key", full.SecretItemKey);
                Assert.Equal("kv", full.SecretMount);
                Assert.Equal("secret/data/mcp/full", full.SecretPath);
                Assert.Equal("api_token", full.SecretField);
                Assert.Equal("custom-header", full.AuthShape);
                Assert.Equal("X-Custom-Token", full.CustomHeaderName);
                Assert.Equal("inline-key", full.ApiKey);
                Assert.Equal("{\"X-Env\":\"prod\"}", full.HeadersJson);
                Assert.True(full.AllowPassThroughAuth);
                Assert.Equal("Provide your token", full.DynamicAuthPrompt);
                Assert.True(full.EnableOAuth3Lo);
                Assert.Equal("cid-123", full.OAuthClientId);
                Assert.Equal("csec-456", full.OAuthClientSecret);
                Assert.Equal("https://idp.example/auth", full.OAuthAuthorizationUrl);
                Assert.Equal("https://idp.example/token", full.OAuthTokenUrl);
                Assert.Equal("openid profile", full.OAuthScopes);
                Assert.Equal("https://mcg.example/cb", full.OAuthRedirectUri);
                Assert.Equal("root", full.HealthCheckMode);
                Assert.Equal(45, full.RequestTimeoutSeconds);
                Assert.Equal(3, full.MaxConcurrentRequests);
                Assert.Equal("session_id", full.ConcurrencyKeyField);

                var minimal = await serverRepo.GetServerByIdAsync("minimal-server");
                Assert.NotNull(minimal);
                Assert.True(minimal!.Enabled);
                Assert.False(minimal.Hidden);
                Assert.Equal("sse", minimal.Type);
                Assert.Equal("None", minimal.SecretProvider);
                Assert.Equal("bearer", minimal.AuthShape);
                Assert.Equal("ping", minimal.HealthCheckMode);
                Assert.Empty(minimal.Categories);
            }
            finally
            {
                if (File.Exists(tempFile))
                {
                    File.Delete(tempFile);
                }
            }
        }

        [Fact]
        [Requirement("DB-SEEDER-CUSTOM-SERVERS-MODE", "DB", RequirementType.Positive, "CatalogDatabaseSeeder respects MCG_CUSTOM_SERVERS_MODE: seed-only preserves UI edits across restarts while managed overwrites existing servers without disabling omitted enabled flags.")]
        public async Task CatalogDatabaseSeeder_SyncModes_SeedOnlyPreservesUiEditsAndManagedOverwrites()
        {
            var dbName = $"CustomServersMode_{Guid.NewGuid():N}";
            using var anchorConn = new SqliteConnection($"Data Source={dbName};Mode=Memory;Cache=Shared");
            anchorConn.Open();
            DatabaseInitializer.InitializeDatabase(anchorConn);

            var mockFactory = new Mock<IDbConnectionFactory>();
            mockFactory.Setup(f => f.CreateConnection()).Returns(() => new SqliteConnection($"Data Source={dbName};Mode=Memory;Cache=Shared"));
            mockFactory.Setup(f => f.ProviderName).Returns("sqlite");
            var serverRepo = new DatabaseRepository(mockFactory.Object);

            var tempFile = Path.Combine(Path.GetTempPath(), $"custom_servers_mode_{Guid.NewGuid():N}.json");
            try
            {
                await File.WriteAllTextAsync(tempFile, """
                [
                  {
                    "id": "app-server",
                    "displayName": "From JSON",
                    "url": "http://json:8080/mcp",
                    "type": "http",
                    "categories": ["services"]
                  }
                ]
                """);

                // 1. First startup (default seed-only mode) inserts the server enabled by default
                CatalogDatabaseSeeder.SeedCatalogServers(serverRepo, NullLogger.Instance, null, tempFile);
                var seeded = await serverRepo.GetServerByIdAsync("app-server");
                Assert.NotNull(seeded);
                Assert.True(seeded!.Enabled);
                Assert.Equal("From JSON", seeded.DisplayName);

                // 2. Simulate user editing server in the UI
                seeded.DisplayName = "Edited In UI";
                seeded.Enabled = false;
                seeded.Categories = new List<string> { "custom-ui" };
                await serverRepo.SaveServerAsync(seeded);

                // 3. Second startup in default seed-only mode preserves UI edits
                CatalogDatabaseSeeder.SeedCatalogServers(serverRepo, NullLogger.Instance, null, tempFile);
                var afterSeedOnly = await serverRepo.GetServerByIdAsync("app-server");
                Assert.NotNull(afterSeedOnly);
                Assert.Equal("Edited In UI", afterSeedOnly!.DisplayName);
                Assert.False(afterSeedOnly.Enabled);
                Assert.Equal(new List<string> { "custom-ui" }, afterSeedOnly.Categories);

                // 4. Startup in managed mode overwrites from JSON and keeps omitted enabled=true
                var managedConfig = new ConfigurationBuilder()
                    .AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        { CatalogDatabaseSeeder.ModeConfigKey, CatalogDatabaseSeeder.ManagedMode }
                    })
                    .Build();
                CatalogDatabaseSeeder.SeedCatalogServers(serverRepo, NullLogger.Instance, managedConfig, tempFile);
                var afterManaged = await serverRepo.GetServerByIdAsync("app-server");
                Assert.NotNull(afterManaged);
                Assert.Equal("From JSON", afterManaged!.DisplayName);
                Assert.True(afterManaged.Enabled);
                Assert.Equal(new List<string> { "services" }, afterManaged.Categories);
            }
            finally
            {
                if (File.Exists(tempFile))
                {
                    File.Delete(tempFile);
                }
            }
        }

        [Fact]
        [Requirement("DB-SEEDER-CUSTOM-SERVERS-PERSIST", "DB", RequirementType.Positive, "CatalogDatabaseSeeder logs a warning when custom_servers.json uses legacy singular 'category' instead of 'categories'.")]
        public async Task CatalogDatabaseSeeder_LegacyCategoryProperty_LogsWarning()
        {
            var dbName = $"CustomServersWarn_{Guid.NewGuid():N}";
            using var anchorConn = new SqliteConnection($"Data Source={dbName};Mode=Memory;Cache=Shared");
            anchorConn.Open();
            DatabaseInitializer.InitializeDatabase(anchorConn);

            var mockFactory = new Mock<IDbConnectionFactory>();
            mockFactory.Setup(f => f.CreateConnection()).Returns(() => new SqliteConnection($"Data Source={dbName};Mode=Memory;Cache=Shared"));
            mockFactory.Setup(f => f.ProviderName).Returns("sqlite");
            var serverRepo = new DatabaseRepository(mockFactory.Object);

            var mockLogger = new Mock<Microsoft.Extensions.Logging.ILogger>();
            var tempFile = Path.Combine(Path.GetTempPath(), $"custom_servers_warn_{Guid.NewGuid():N}.json");
            try
            {
                await File.WriteAllTextAsync(tempFile, """
                [
                  {
                    "id": "legacy-cat-server",
                    "displayName": "Legacy Cat",
                    "url": "http://legacy:8080/sse",
                    "category": "infrastructure"
                  }
                ]
                """);

                CatalogDatabaseSeeder.SeedCatalogServers(serverRepo, mockLogger.Object, null, tempFile);

                mockLogger.Verify(
                    x => x.Log(
                        Microsoft.Extensions.Logging.LogLevel.Warning,
                        It.IsAny<Microsoft.Extensions.Logging.EventId>(),
                        It.Is<It.IsAnyType>((v, _) => v.ToString()!.Contains("category") && v.ToString()!.Contains("categories")),
                        It.IsAny<Exception?>(),
                        It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                    Times.Once);
            }
            finally
            {
                if (File.Exists(tempFile))
                {
                    File.Delete(tempFile);
                }
            }
        }

        [Fact]
        [Requirement("MCP-10", "MCP", RequirementType.Positive, "DockerAutoDiscoveryService handles missing Docker socket gracefully without throwing unhandled exceptions.")]
        public async Task DockerAutoDiscovery_ScanContainers_HandlesMissingSocketGracefully()
        {
            var (sp, _) = CreateServiceProvider();
            var logger = NullLogger<DockerAutoDiscoveryService>.Instance;

            var discovery = new DockerAutoDiscoveryService(sp, logger);
            var act = async () =>
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
                try
                {
                    await discovery.StartAsync(cts.Token);
                    await discovery.StopAsync(cts.Token);
                }
                catch (OperationCanceledException) { }
            };

            var exception = await Record.ExceptionAsync(act);
            Assert.Null(exception);
        }

        [Fact]
        [Requirement("MCP-12", "MCP", RequirementType.Positive, "SemanticSearchService gracefully handles fallback execution when embedding provider is unconfigured.")]
        public async Task SemanticSearchService_Fallback_With_DummyEmbeddings()
        {
            var toolsList = new List<object>
            {
                new { name = "docker__list_containers", description = "List docker containers" },
                new { name = "plex__get_sessions", description = "Get Plex active streams" }
            };

            var dummyEmbedding = new DummyEmbeddingService();
            var results = await SemanticSearchService.SearchToolsSemanticAsync("docker", toolsList, dummyEmbedding);
            Assert.NotNull(results);
            Assert.NotEmpty(results);
        }
    }
}
