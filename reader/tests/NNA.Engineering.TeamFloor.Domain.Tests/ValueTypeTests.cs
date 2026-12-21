using NNA.Engineering.TeamFloor.Domain.Common;

namespace NNA.Engineering.TeamFloor.Domain.Tests;

public class ValueTypeTests
{
    [Fact]
    public void Maps_compare_by_entries_whatever_their_order()
    {
        var a = new ValueMap<string>([new("x", "1"), new("y", "2")]);
        var b = new ValueMap<string>([new("y", "2"), new("x", "1")]);
        // Shouldly compares anything enumerable item by item, in order; ValueMap's own equality ignores order.
        a.Equals(b).ShouldBeTrue();
        a.GetHashCode().ShouldBe(b.GetHashCode());
        a.Equals(new ValueMap<string>([new("x", "1")])).ShouldBeFalse();
        a.Equals(new ValueMap<string>([new("x", "1"), new("y", "3")])).ShouldBeFalse();
        a.Keys.ShouldBe(["x", "y"]);
    }

    [Fact]
    public void A_repeated_key_keeps_the_last_value_in_the_first_place()
    {
        var map = new ValueMap<string>([new("x", "1"), new("y", "2"), new("x", "3")]);
        map.ToList().ShouldBe([new("x", "3"), new("y", "2")]);
    }

    [Fact]
    public void Lists_compare_by_items_in_order()
    {
        new ValueList<int>([1, 2]).Equals(new ValueList<int>([1, 2])).ShouldBeTrue();
        new ValueList<int>([1, 2]).Equals(new ValueList<int>([2, 1])).ShouldBeFalse();
    }
}
