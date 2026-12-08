using System.Text.Json;

namespace ModelContextGateway.Infrastructure.Persistence.DatabaseSeeders
{
    public static class CatalogDatabaseSeeder
    {
        public const string ModeConfigKey = "MCG_CUSTOM_SERVERS_MODE";
        public const string SeedOnlyMode = "seed-only";
        public const string ManagedMode = "managed";

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public static void SeedCatalogServers(
            IDbConnectionFactory dbFactory,
            ILogger logger,
            IConfiguration? configuration = null,
            string? customServersPath = null)
        {
            var serverRepo = new DatabaseRepository(dbFactory, configuration);
            SeedCatalogServers(serverRepo, logger, configuration, customServersPath);
        }

        public static void SeedCatalogServers(
            IServerRepository serverRepo,
            ILogger logger,
            IConfiguration? configuration = null,
            string? customServersPath = null)
        {
            var resolvedPath = customServersPath
                ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "custom_servers.json");

            if (!File.Exists(resolvedPath))
            {
                return;
            }

            var mode = ResolveSyncMode(configuration, logger);

            try
            {
                logger.LogInformation(
                    "Found custom_servers.json at {Path}. Processing configuration in '{Mode}' mode...",
                    resolvedPath,
                    mode);

                var jsonContent = File.ReadAllText(resolvedPath);
                using var doc = JsonDocument.Parse(jsonContent);
                if (doc.RootElement.ValueKind != JsonValueKind.Array)
                {
                    logger.LogWarning("custom_servers.json root element must be a JSON array. Skipping.");
                    return;
                }

                HashSet<string>? existingIds = null;
                if (mode == SeedOnlyMode)
                {
                    var existing = serverRepo.GetServersAsync().GetAwaiter().GetResult();
                    existingIds = existing
                        .Select(s => s.Id)
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);
                }

                foreach (var element in doc.RootElement.EnumerateArray())
                {
                    if (element.ValueKind != JsonValueKind.Object)
                    {
                        logger.LogWarning("Skipping non-object entry in custom_servers.json.");
                        continue;
                    }

                    var server = element.Deserialize<McpServer>(JsonOptions);
                    if (server == null || string.IsNullOrWhiteSpace(server.Id))
                    {
                        logger.LogWarning("Skipping custom_servers.json entry with missing or empty 'id'.");
                        continue;
                    }

                    WarnIfLegacyCategoryUsed(element, server.Id, logger);
                    NormalizeDefaults(server);

                    if (mode == SeedOnlyMode && existingIds != null && existingIds.Contains(server.Id))
                    {
                        logger.LogDebug(
                            "Skipping existing server '{ServerId}' from custom_servers.json because sync mode is '{Mode}'.",
                            server.Id,
                            SeedOnlyMode);
                        continue;
                    }

                    serverRepo.SaveServerAsync(server).GetAwaiter().GetResult();
                    existingIds?.Add(server.Id);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to load custom servers from JSON.");
            }
        }

        private static string ResolveSyncMode(IConfiguration? configuration, ILogger logger)
        {
            var raw = configuration?[ModeConfigKey]
                ?? configuration?["CustomServers:Mode"]
                ?? Environment.GetEnvironmentVariable(ModeConfigKey);

            if (string.IsNullOrWhiteSpace(raw))
            {
                return SeedOnlyMode;
            }

            var normalized = raw.Trim().ToLowerInvariant();
            if (normalized == SeedOnlyMode || normalized == ManagedMode)
            {
                return normalized;
            }

            logger.LogWarning(
                "Unrecognized {Key} value '{Value}'. Falling back to '{DefaultMode}'. Supported values: '{SeedOnly}', '{Managed}'.",
                ModeConfigKey,
                raw,
                SeedOnlyMode,
                SeedOnlyMode,
                ManagedMode);
            return SeedOnlyMode;
        }

        private static void WarnIfLegacyCategoryUsed(JsonElement element, string serverId, ILogger logger)
        {
            var hasCategory = false;
            var hasCategories = false;
            foreach (var prop in element.EnumerateObject())
            {
                if (string.Equals(prop.Name, "category", StringComparison.OrdinalIgnoreCase))
                {
                    hasCategory = true;
                }
                else if (string.Equals(prop.Name, "categories", StringComparison.OrdinalIgnoreCase))
                {
                    hasCategories = true;
                }
            }

            if (hasCategory && !hasCategories)
            {
                logger.LogWarning(
                    "Server '{ServerId}' in custom_servers.json specifies unrecognized property 'category'. Use 'categories' (a JSON array of strings) instead.",
                    serverId);
            }
        }

        private static void NormalizeDefaults(McpServer server)
        {
            server.DisplayName ??= string.Empty;
            server.Url ??= string.Empty;
            server.Categories ??= new List<string>();

            if (string.IsNullOrWhiteSpace(server.Type))
            {
                server.Type = "sse";
            }

            if (string.IsNullOrWhiteSpace(server.SecretProvider))
            {
                server.SecretProvider = "None";
            }

            if (string.IsNullOrWhiteSpace(server.AuthShape))
            {
                server.AuthShape = "bearer";
            }

            if (string.IsNullOrWhiteSpace(server.HealthCheckMode))
            {
                server.HealthCheckMode = "ping";
            }
        }
    }
}
