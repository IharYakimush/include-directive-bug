using HotChocolate.Execution;
using HotChocolate.Text.Json;
using Microsoft.Extensions.DependencyInjection;

using System.Buffers;
using System.Text;
using System.Text.Json;
using GreenDonut.Data;
using Microsoft.EntityFrameworkCore;

namespace ConsoleApp2
{
    internal class Program
    {
        static void Main(string[] _)
        {
            ServiceCollection service = new ServiceCollection();

            service.AddDbContextFactory<TestContext>(b => b.UseInMemoryDatabase("TestDatabase"));

            service.AddGraphQLServer()
                
                .AddWarmupTask(async (executor, cancellationToken) =>
                {
                    IServiceProvider sp = executor.Schema.GetRootServiceProvider();
                    await sp.GetRequiredService<TestContext>().Database.EnsureCreatedAsync(cancellationToken);
                })
                .RegisterDbContextFactory<TestContext>()
                .AddQueryType(q =>
                {
                    q.Field("test").Resolve(async (rc, ct) =>
                        await rc.DataLoader<ITestEntityByIdDataLoader>()
                            .Select(rc.Selection)
                            .LoadRequiredAsync("1", cancellationToken: ct));
                }).AddConsoleApp2Types();
            IServiceProvider serviceProvider = service.BuildServiceProvider();

            IRequestExecutor executor = serviceProvider.GetRequestExecutorAsync().GetAwaiter().GetResult();

            string query = """
                query { 
                    t1:test{
                        name
                    }
                    t2:test{
                        name2
                    }
                    t3:test{
                        name3
                    }
                    t4:test{
                        name4
                    }
                }
                """;

            var result = executor.ExecuteAsync(b => b.SetDocument(query)
                .SetVariableValues(new Dictionary<string, object?> { { "value", true } }))
                .GetAwaiter().GetResult();

            Print(result);
        }

        private static void Print(IExecutionResult result)
        {
            ArrayBufferWriter<byte> bufferWriter = new ArrayBufferWriter<byte>();
            JsonWriter writer = new JsonWriter(bufferWriter, new JsonWriterOptions { Indented = true });
            result.ExpectOperationResult().Data!.Value.Formatter.WriteDataTo(writer);

            string json = Encoding.UTF8.GetString(bufferWriter.WrittenSpan);

            Console.WriteLine(json);
        }
    }
    public class TestEntity
    {
        public string Id { get; set; }
        public string Name { get; set; }
    }

    public class TestEntityType : ObjectType<TestEntity>
    {
        protected override void Configure(IObjectTypeDescriptor<TestEntity> descriptor)
        {
            descriptor.BindFieldsExplicitly();

            descriptor.Field(t => t.Id);
            descriptor.Field(t => t.Name);

            descriptor.Field("name2").Type<StringType>().ParentRequires("Name").Resolve(rc => rc.Parent<TestEntity>().Name); // not working
            descriptor.Field("name3").Type<StringType>().ParentRequires<TestEntity>("Name").Resolve(rc => rc.Parent<TestEntity>().Name);
            descriptor.Field("name4").Type<StringType>().ParentRequires<TestEntity>(x=>x.Name).Resolve(rc => rc.Parent<TestEntity>().Name);
        }
    }   

    public class TestContext : DbContext
    {
        public TestContext(DbContextOptions<TestContext> options) : base(options)
        {

        }

        public DbSet<TestEntity> TestEntities { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<TestEntity>().HasData(new TestEntity { Id = "1", Name = "Test Entity" });
        }
    }

    public static class TestEntityLoader
    {
        [DataLoader]
        public static async Task<IReadOnlyDictionary<string, TestEntity>> GetTestEntityByIdAsync(
            IReadOnlyList<string> ids,
            TestContext context,
            ISelectorBuilder selectorBuilder,
            CancellationToken cancellationToken)
        {
            return await context.TestEntities
                .Where(x => ids.Contains(x.Id))
                .Select(x => x.Id, selectorBuilder)
                .ToDictionaryAsync(x => x.Id, cancellationToken);
        }
    }
}