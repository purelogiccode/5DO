using System;
using System.Linq;
using System.Reflection;
using FiveDo.Host;

namespace FiveDo.Tests.Host;

public sealed class AppSettingsSchemaTests
{
    [Fact]
    public void EveryPersistentPropertyBelongsToOneSection()
    {
        string[] properties = typeof(AppSettings)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.SetMethod?.IsPublic == true && property.GetIndexParameters().Length == 0)
            .Select(property => property.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(168, properties.Length);
        Assert.Equal(
            properties,
            AppSettingsSchema.PropertySections.Keys.OrderBy(name => name, StringComparer.Ordinal),
            StringComparer.Ordinal);
        Assert.All(properties, name => Assert.True(Enum.IsDefined(AppSettingsSchema.GetSection(name))));
    }

    [Fact]
    public void SectionsAreNonEmptyAndDisjoint()
    {
        AppSettingsSection[] sections = Enum.GetValues<AppSettingsSection>();
        string[][] propertySets = sections
            .Select(section => AppSettingsSchema.GetPropertyNames(section).ToArray())
            .ToArray();

        Assert.All(sections, section => Assert.NotEmpty(AppSettingsSchema.GetPropertyNames(section)));
        Assert.Equal(
            AppSettingsSchema.PropertySections.Count,
            propertySets.Sum(names => names.Length));
        Assert.Equal(
            AppSettingsSchema.PropertySections.Count,
            propertySets.SelectMany(names => names).Distinct(StringComparer.Ordinal).Count());
    }
}
