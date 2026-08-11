using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using System.IO;

namespace Classifier.Persistence;

/// <summary>
/// Factory class used at design time to create the database context.
/// </summary>
public class ClassifierDbContextFactory
    : IDesignTimeDbContextFactory<ClassifierDbContext>
{
    /// <summary>
    /// Creates a new instance of ClassifierDbContext using configuration settings.
    /// </summary>
    /// <param name="args">Command-line arguments.</param>
    /// <returns>A configured ClassifierDbContext instance.</returns>
    public ClassifierDbContext CreateDbContext(string[] args)
    {
        // Design-time tooling does not run through the web host, so the
        // configuration sources are rebuilt here. User secrets and environment
        // variables are included so the connection string never has to be
        // committed to appsettings.json.
        var configuration = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Local.json", optional: true)
            .AddUserSecrets<ClassifierDbContextFactory>(optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString =
            configuration.GetConnectionString("DefaultConnection")
            ?? Environment.GetEnvironmentVariable("DB_CONNECTION");

        if (string.IsNullOrEmpty(connectionString))
        {
            throw new InvalidOperationException(
                "Connection string not found. Set ConnectionStrings:DefaultConnection "
                + "in user secrets, or DB_CONNECTION in the environment.");
        }

        var optionsBuilder = new DbContextOptionsBuilder<ClassifierDbContext>();
        optionsBuilder.UseSqlServer(connectionString);

        return new ClassifierDbContext(optionsBuilder.Options);
    }
}