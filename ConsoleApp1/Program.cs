using HotChocolate.Execution;
using HotChocolate.Text.Json;
using Microsoft.Extensions.DependencyInjection;

using System.Buffers;
using System.Text;
using System.Text.Json;
using GreenDonut.Data;
using Microsoft.EntityFrameworkCore;

namespace ConsoleApp1
{
    internal class Program
    {
        static void Main(string[] args)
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
                    q.Field("test").Argument("ids", a => a.Type<NonNullType<ListType<NonNullType<StringType>>>>()).Resolve(async (rc, ct) =>
                        await rc.DataLoader<ITestEntityByIdDataLoader>()
                            .Select(rc.Selection)
                            .LoadRequiredAsync(rc.ArgumentValue<string[]>("ids"), cancellationToken: ct));
                }).AddConsoleApp1Types();
            IServiceProvider serviceProvider = service.BuildServiceProvider();

            IRequestExecutor executor = serviceProvider.GetRequestExecutorAsync().GetAwaiter().GetResult();

            string query = """
                query ($value: Boolean!){ 
                    t1:test(ids: ["1"]){
                        id
                        name
                    }
                    t2:test(ids: ["2"]) @include(if: true){
                        id
                        name
                    }
                    t3:test(ids: ["3"]) @include(if: $value){
                        id
                        name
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

    public class TestContext : DbContext
    {
        public TestContext(DbContextOptions<TestContext> options) : base(options)
        {

        }

        public DbSet<TestEntity> TestEntities { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<TestEntity>().HasData(
                new TestEntity { Id = "1", Name = "Test Entity 1" },
                new TestEntity { Id = "2", Name = "Test Entity 2" },
                new TestEntity { Id = "3", Name = "Test Entity 3" });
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