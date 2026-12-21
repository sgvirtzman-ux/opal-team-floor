using System.Collections;

namespace NNA.Engineering.TeamFloor.Domain.Common;

/// <summary>
/// An immutable string-keyed map compared by its entries, whatever their order, so records holding
/// one compare by value. It keeps the order entries were added in, for output.
/// </summary>
public sealed class ValueMap<TValue> : IReadOnlyDictionary<string, TValue>, IEquatable<ValueMap<TValue>>
{
    private readonly List<KeyValuePair<string, TValue>> _ordered;
    private readonly Dictionary<string, TValue> _lookup;

    public ValueMap(IEnumerable<KeyValuePair<string, TValue>> entries)
    {
        _ordered = [];
        _lookup = new Dictionary<string, TValue>(StringComparer.Ordinal);
        foreach (var (key, value) in entries)
        {
            if (_lookup.ContainsKey(key))
            {
                // A later value for the same key wins, in the first one's place.
                var at = _ordered.FindIndex(e => e.Key == key);
                _ordered[at] = new(key, value);
            }
            else
            {
                _ordered.Add(new(key, value));
            }
            _lookup[key] = value;
        }
    }

    public static ValueMap<TValue> Empty { get; } = new([]);

    public int Count => _ordered.Count;

    public TValue this[string key] => _lookup[key];

    public IEnumerable<string> Keys => _ordered.Select(e => e.Key);

    public IEnumerable<TValue> Values => _ordered.Select(e => e.Value);

    public bool ContainsKey(string key) => _lookup.ContainsKey(key);

    public bool TryGetValue(string key, out TValue value) => _lookup.TryGetValue(key, out value!);

    public IEnumerator<KeyValuePair<string, TValue>> GetEnumerator() => _ordered.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public bool Equals(ValueMap<TValue>? other)
    {
        if (other is null || other.Count != Count)
        {
            return false;
        }
        foreach (var (key, value) in _lookup)
        {
            if (!other._lookup.TryGetValue(key, out var theirs) || !EqualityComparer<TValue>.Default.Equals(value, theirs))
            {
                return false;
            }
        }
        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as ValueMap<TValue>);

    public override int GetHashCode()
    {
        // Order-independent, to agree with Equals.
        var hash = 0;
        foreach (var (key, value) in _lookup)
        {
            hash ^= HashCode.Combine(key, value);
        }
        return hash;
    }
}
