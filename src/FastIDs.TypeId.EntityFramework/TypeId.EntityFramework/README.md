# FastIDs.TypeId.EntityFramework

[Entity Framework Core](https://learn.microsoft.com/ef/core/) integration for [FastIDs.TypeId](https://www.nuget.org/packages/FastIDs.TypeId):
value converters, a model convention and client-side value generators for `TypeId`, `TypeIdDecoded`, `TypeId<T>` and `TypeIdDecoded<T>`.

Requires EF Core 8.0 or later.

## Installation

```
dotnet add package FastIDs.TypeId.EntityFramework
```

## Quick start

Register the convention once. Every `TypeId` / `TypeIdDecoded` property (nullable ones too) in the model is then
mapped to a `varchar(90)`-like column automatically:

```csharp
using FastIDs.TypeId;
using FastIDs.TypeId.EntityFramework;

public class MyContext : DbContext
{
    public DbSet<User> Users => Set<User>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        => configurationBuilder.ConfigureForTypeId();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.Entity<User>().Property(u => u.Id).HasTypeIdGenerator("user");
}

public class User
{
    public TypeId Id { get; set; }
    public string Name { get; set; } = "";
}
```

`HasTypeIdGenerator("user")` generates a new UUIDv7-based ID on the client whenever an entity with a default `Id` is
added, so `context.Users.Add(new User { Name = "Ann" })` just works.

## Generic TypeIds

`ConfigureForTypeId` maps `TypeId<T>` and `TypeIdDecoded<T>` in the same way. The prefix comes from the `[TypeId]` attribute of the entity,
so the property-level methods don't need it:

```csharp
modelBuilder.Entity<User>().Property(u => u.Id).HasTypeIdGenerator();
modelBuilder.Entity<Order>().Property(o => o.Id).HasTypeIdGuidConversion().HasTypeIdGenerator();

[TypeId("user")]
public class User
{
    public TypeId<User> Id { get; set; }
}
```

* The columns are the same, so replacing `TypeId` with `TypeId<User>` doesn't need a migration.
* Reading an ID of another entity from a string column throws `FormatException`.
* Unset (`default`) IDs are stored as `NULL` in string columns, so saving them to a required column fails. Saving them to a UUID column throws `InvalidOperationException`,
  so use nullable properties (`TypeId<User>?`) for optional IDs. `TypeIdDecoded<T>` with `Guid.Empty` is the default value too.
* `HasTypeIdGuidConversion()` can't be called for nullable properties. Use `HasConversion(new TypeIdToGuidConverter<User>())` for them instead.
* Foreign keys of a UUID key are stored as UUIDs automatically unless you configure them differently. Foreign keys of type `TypeId` have to be configured explicitly.
* The converters are `TypeIdToStringConverter<T>`, `TypeIdDecodedToStringConverter<T>`, `TypeIdToGuidConverter<T>` and `TypeIdDecodedToGuidConverter<T>`.
  They don't need a special comparer.

## Storage options

| Mapping | Column | Types per column | Notes |
|---|---|---|---|
| `ConfigureForTypeId()` (default) | string, max length 90, non-unicode | any | Zero-copy write for `TypeId` (it already holds the string). Values keep the readable `user_...` form in the database. |
| `HasTypeIdGuidConversion("user")` | native UUID | exactly one, fixed in the mapping | 16 bytes, smallest and fastest index. Writing a `TypeId` of another type throws instead of silently changing it. |

Mix them freely, the property-level mapping wins over the convention:

```csharp
modelBuilder.Entity<Order>().Property(o => o.Id)
    .HasTypeIdGuidConversion("order")
    .HasTypeIdGenerator("order");
```

You can also configure a property with the converters directly: `TypeIdToStringConverter`, `TypeIdDecodedToStringConverter`,
`TypeIdToGuidConverter`, `TypeIdDecodedToGuidConverter`. Always pair them with the matching comparer
(`TypeIdValueComparer` / `TypeIdDecodedValueComparer`):

```csharp
modelBuilder.Entity<User>().Property(u => u.Id)
    .HasConversion<TypeIdToStringConverter, TypeIdValueComparer>();
```

EF Core hashes `default` values (for example a foreign key that isn't populated yet while an entity graph is attached),
and `default(TypeId).GetHashCode()` throws. `TypeIdValueComparer` handles it. `ConfigureForTypeId` and
`HasTypeIdGuidConversion` register the comparers for you.

### Which one to use?

* The string mapping is the safest default: self-describing values, any type in any column, works on every provider.
  `TypeId` is the cheapest type to use with it because converting it to and from a string doesn't allocate.
* Prefer the UUID mapping when you have a single type per column and care about index size and insert speed. 
  UUIDv7 is time-ordered, which keeps B-tree inserts append-mostly on PostgreSQL and MySQL.
  SQL Server sorts `uniqueidentifier` values in a different byte order, so IDs are not sorted by creation time there.
* String columns are compared using the database collation. If you sort or range-query by a string TypeId column,
  use a binary/ordinal collation to get ordinal ordering consistent with `TypeId.CompareTo`.

## Limitations

* **Compiled models** (`dotnet ef dbcontext optimize`) and the EF Core features built on them (precompiled queries, Native AOT)
  are not supported yet. The compiled model generator can't emit C# literals for the `TypeId` / `TypeIdDecoded` structs, and
  per-property settings that take the TypeId type (`HasTypeIdGenerator`, `HasTypeIdGuidConversion`) can't be expressed
  by type, which the generator requires.
* A `GUID` column doesn't store the TypeId type, so every value written must have the type configured in the mapping.
