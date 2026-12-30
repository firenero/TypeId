using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace FastIDs.TypeId.EntityFramework.Tests;

[TestFixture]
public class GenericTypeIdTests
{
    private const string Suffix = "01h455vb4pex5vsknk084sn02q";
    private static readonly Guid Uuid = new("01890a5d-ac96-774b-bcce-b302099a8057");

    private SqliteConnection _connection = null!;

    [TypeId("customer")]
    public class Customer
    {
        public TypeId<Customer> Id { get; set; }
        public TypeId<Customer>? ReferrerId { get; set; }
        public string Name { get; set; } = "";
        public List<Purchase> Purchases { get; set; } = new();
    }

    /// <summary>Stored as a UUID, references a string key.</summary>
    [TypeId("purchase")]
    public class Purchase
    {
        public TypeId<Purchase> Id { get; set; }
        public TypeId<Customer> CustomerId { get; set; }
        public Customer? Customer { get; set; }
        public List<PurchaseLine> Lines { get; set; } = new();
    }

    /// <summary>References a UUID key without configuring the foreign keys.</summary>
    [TypeId("line")]
    public class PurchaseLine
    {
        public TypeIdDecoded<PurchaseLine> Id { get; set; }
        public TypeId<Purchase> PurchaseId { get; set; }
        public TypeId<Purchase>? ReplacedPurchaseId { get; set; }
        public Purchase? Purchase { get; set; }
        public Audit Audit { get; set; } = new();
    }

    public class Audit
    {
        public TypeId<Customer> CreatedBy { get; set; }
        public TypeIdDecoded<Customer> ApprovedBy { get; set; }
    }

    [TypeId("payment")]
    public class Payment
    {
        public TypeIdDecoded<Payment> Id { get; set; }
        public TypeIdDecoded<Payment>? RefundOf { get; set; }
    }

    private class GenericTypeIdContext(DbContextOptions<GenericTypeIdContext> options) : DbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) => configurationBuilder.ConfigureForTypeId();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Customer>(b =>
            {
                b.Property(x => x.Id).HasTypeIdGenerator();
                b.HasOne<Customer>().WithMany().HasForeignKey(x => x.ReferrerId);
            });
            modelBuilder.Entity<Purchase>().Property(x => x.Id).HasTypeIdGuidConversion().HasTypeIdGenerator();
            modelBuilder.Entity<PurchaseLine>(b =>
            {
                b.Property(x => x.Id).HasTypeIdGenerator();
                b.HasOne<Purchase>().WithMany().HasForeignKey(x => x.ReplacedPurchaseId);
                b.ComplexProperty(x => x.Audit);
            });
            modelBuilder.Entity<Payment>().Property(x => x.Id).HasTypeIdGuidConversion().HasTypeIdGenerator();
        }
    }

    [SetUp]
    public void SetUp()
    {
        _connection = new("DataSource=:memory:");
        _connection.Open();
        using var context = CreateContext();
        context.Database.EnsureCreated();
    }

    [TearDown]
    public void TearDown() => _connection.Dispose();

    private GenericTypeIdContext CreateContext() => new(new DbContextOptionsBuilder<GenericTypeIdContext>().UseSqlite(_connection).Options);

    private object? ExecuteScalar(string sql)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    [TestCase(typeof(Customer), nameof(Customer.Id), "varchar(90)", typeof(TypeIdToStringConverter<Customer>))]
    [TestCase(typeof(Customer), nameof(Customer.ReferrerId), "varchar(90)", typeof(TypeIdToStringConverter<Customer>))]
    [TestCase(typeof(Purchase), nameof(Purchase.Id), "uniqueidentifier", typeof(TypeIdToGuidConverter<Purchase>))]
    [TestCase(typeof(Purchase), nameof(Purchase.CustomerId), "varchar(90)", typeof(TypeIdToStringConverter<Customer>))]
    [TestCase(typeof(PurchaseLine), nameof(PurchaseLine.Id), "varchar(90)", typeof(TypeIdDecodedToStringConverter<PurchaseLine>))]
    [TestCase(typeof(PurchaseLine), nameof(PurchaseLine.PurchaseId), "uniqueidentifier", typeof(TypeIdToGuidConverter<Purchase>))]
    [TestCase(typeof(PurchaseLine), nameof(PurchaseLine.ReplacedPurchaseId), "uniqueidentifier", typeof(TypeIdToGuidConverter<Purchase>))]
    [TestCase(typeof(Payment), nameof(Payment.Id), "uniqueidentifier", typeof(TypeIdDecodedToGuidConverter<Payment>))]
    [TestCase(typeof(Payment), nameof(Payment.RefundOf), "varchar(90)", typeof(TypeIdDecodedToStringConverter<Payment>))]
    public void Model_SqlServer(Type entity, string propertyName, string columnType, Type converter)
    {
        var options = new DbContextOptionsBuilder<GenericTypeIdContext>().UseSqlServer("Server=(none);Database=TypeIdTests;Trusted_Connection=True;").Options;
        using var context = new GenericTypeIdContext(options);

        var property = context.GetService<IDesignTimeModel>().Model.FindEntityType(entity)!.FindProperty(propertyName)!;

        property.GetColumnType().Should().Be(columnType);
        property.GetValueConverter().Should().BeOfType(converter);
        property.IsNullable.Should().Be(Nullable.GetUnderlyingType(property.ClrType) is not null);
        property.ValueGenerated.Should().Be(propertyName == "Id" ? ValueGenerated.OnAdd : ValueGenerated.Never);
    }

    [Test]
    public void Graph_WithGeneratedKeys_RoundTrips()
    {
        var approver = TypeId<Customer>.New();
        var line = new PurchaseLine { Audit = { CreatedBy = approver.Encode(), ApprovedBy = approver } };
        var customer = new Customer { Name = "Ann", Purchases = { new Purchase { Lines = { line } }, new Purchase() } };
        using (var context = CreateContext())
        {
            context.Add(customer);
            context.SaveChanges();
        }

        ExecuteScalar("SELECT Id FROM Customer").Should().Be(customer.Id.ToString());
        Guid.Parse((string)ExecuteScalar("SELECT PurchaseId FROM PurchaseLine")!).Should().Be(customer.Purchases[0].Id.Decode().Id);

        using (var context = CreateContext())
        {
            var loaded = context.Set<Customer>().Include(x => x.Purchases).ThenInclude(x => x.Lines).Single();
            loaded.Id.Should().Be(customer.Id);
            loaded.ReferrerId.Should().BeNull();
            loaded.Purchases.Select(x => x.Id).Should().BeEquivalentTo(customer.Purchases.Select(x => x.Id));
            loaded.Purchases.Should().OnlyContain(x => x.CustomerId == customer.Id);
            var loadedLine = loaded.Purchases.SelectMany(x => x.Lines).Single();
            loadedLine.Id.Should().Be(line.Id);
            loadedLine.PurchaseId.Should().Be(line.PurchaseId);
            loadedLine.Audit.CreatedBy.Should().Be(approver.Encode());
            loadedLine.Audit.ApprovedBy.Should().Be(approver);
        }
    }

    [Test]
    public void Queries_ConvertParameters()
    {
        var customer = new Customer { Id = TypeId<Customer>.New().Encode(), Name = "Ann" };
        var purchase = new Purchase { Customer = customer };
        var payment = new Payment { Id = TypeId<Payment>.FromUuidV7(Uuid) };
        using (var context = CreateContext())
        {
            context.AddRange(purchase, payment, new Customer { Name = "Bob", ReferrerId = customer.Id }, new Purchase { Customer = customer }, new Payment { RefundOf = payment.Id });
            context.SaveChanges();
        }

        using (var context = CreateContext())
        {
            var ids = new[] { purchase.Id };
            context.Set<Customer>().Single(x => x.Id == customer.Id).Name.Should().Be("Ann");
            context.Set<Customer>().Single(x => x.ReferrerId == customer.Id).Name.Should().Be("Bob");
            context.Set<Customer>().Single(x => x.ReferrerId == null).Name.Should().Be("Ann");
            context.Set<Purchase>().Single(x => ids.Contains(x.Id)).Id.Should().Be(purchase.Id);
            context.Set<Purchase>().Count(x => x.CustomerId == customer.Id).Should().Be(2);
            context.Set<Payment>().Single(x => x.Id == payment.Id).RefundOf.Should().BeNull();
            context.Set<Payment>().Single(x => x.RefundOf == payment.Id).Id.Should().NotBe(payment.Id);
            context.Set<Purchase>().Find(purchase.Id).Should().NotBeNull();
            context.Set<Customer>().OrderBy(x => x.Id).Select(x => x.Id).ToList().Should().BeInAscendingOrder();
        }
    }

    [Test]
    public void NonGenericColumn_IsReadAsGeneric()
    {
        using var context = CreateContext();
        ExecuteScalar($"INSERT INTO Customer (Id, Name) VALUES ('customer_{Suffix}', 'Ann')");

        context.Set<Customer>().Single().Id.Decode().Id.Should().Be(Uuid);
    }

    [Test]
    public void IdOfAnotherTypeInDatabase_Throws()
    {
        using var context = CreateContext();
        ExecuteScalar($"INSERT INTO Customer (Id, Name) VALUES ('order_{Suffix}', 'Ann')");

        FluentActions.Invoking(() => context.Set<Customer>().ToList()).Should().Throw<FormatException>().WithMessage("*'customer'*'order'*");
    }

    [TestCase(true, false)]
    [TestCase(false, true)]
    public void DefaultValue_CannotBeStoredInRequiredColumn(bool hasEncoded, bool hasDecoded)
    {
        var id = TypeId<Customer>.New();
        var audit = new Audit { CreatedBy = hasEncoded ? id.Encode() : default, ApprovedBy = hasDecoded ? id : default };
        using var context = CreateContext();
        context.Add(new Purchase { Customer = new Customer(), Lines = { new PurchaseLine { Audit = audit } } });

        FluentActions.Invoking(() => context.SaveChanges()).Should().Throw<DbUpdateException>()
            .WithInnerException<SqliteException>().WithMessage($"*NOT NULL*{(hasEncoded ? nameof(Audit.ApprovedBy) : nameof(Audit.CreatedBy))}*");
    }

    [Test]
    public void DefaultValue_IsNullInOptionalColumn()
    {
        using (var context = CreateContext())
        {
            context.Add(new Payment { RefundOf = default(TypeIdDecoded<Payment>) });
            context.SaveChanges();
        }

        using (var context = CreateContext())
            context.Set<Payment>().Single().RefundOf.Should().BeNull();
    }

    [Test]
    public void Converters_RoundTrip()
    {
        var id = TypeId<Customer>.FromUuidV7(Uuid);

        new TypeIdToStringConverter<Customer>().ConvertToProvider(id.Encode()).Should().Be($"customer_{Suffix}");
        new TypeIdToStringConverter<Customer>().ConvertFromProvider($"customer_{Suffix}").Should().Be(id.Encode());
        new TypeIdDecodedToStringConverter<Customer>().ConvertToProvider(id).Should().Be($"customer_{Suffix}");
        new TypeIdDecodedToStringConverter<Customer>().ConvertFromProvider($"customer_{Suffix}").Should().Be(id);
        new TypeIdToGuidConverter<Customer>().ConvertToProvider(id.Encode()).Should().Be(Uuid);
        new TypeIdToGuidConverter<Customer>().ConvertFromProvider(Uuid).Should().Be(id.Encode());
        new TypeIdDecodedToGuidConverter<Customer>().ConvertToProvider(id).Should().Be(Uuid);
        new TypeIdDecodedToGuidConverter<Customer>().ConvertFromProvider(Uuid).Should().Be(id);
    }

    [Test]
    public void Converters_DefaultValue()
    {
        new TypeIdToStringConverter<Customer>().ConvertToProvider(default(TypeId<Customer>)).Should().BeNull();
        new TypeIdDecodedToStringConverter<Customer>().ConvertToProvider(default(TypeIdDecoded<Customer>)).Should().BeNull();
        FluentActions.Invoking(() => new TypeIdToGuidConverter<Customer>().ConvertToProvider(default(TypeId<Customer>)))
            .Should().Throw<InvalidOperationException>().WithMessage("*default*");
        FluentActions.Invoking(() => new TypeIdDecodedToGuidConverter<Customer>().ConvertToProvider(default(TypeIdDecoded<Customer>)))
            .Should().Throw<InvalidOperationException>().WithMessage("*default*'customer'*");
    }

    [Test]
    public void ExplicitKey_IsNotReplaced()
    {
        var id = TypeId<Customer>.New().Encode();
        using var context = CreateContext();
        var customers = new[] { new Customer { Id = id }, new Customer(), new Customer() };

        context.AddRange(customers.AsEnumerable());

        customers[0].Id.Should().Be(id);
        customers.Select(x => x.Id).Should().OnlyHaveUniqueItems().And.NotContain(default(TypeId<Customer>));
    }
}
