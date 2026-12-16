using System;
using System.Collections.Generic;
using System.Linq;

static class LinqExtensions
{
    public static bool Any<T>(this ReadOnlySpan<T> values, Func<T, bool> predicate)
    {
        for (int i = 0; i < values.Length; i++)
        {
            if (predicate(values[i])) return true;
        }
        return false;
    }

    public static T MaxBy<T, K>(this IEnumerable<T> source, Func<T, K> selector)
    {
        Comparer<K> comparer = Comparer<K>.Default;

        using IEnumerator<T> e = source.GetEnumerator();
        if (!e.MoveNext())
            throw new InvalidOperationException("Sequence contains no elements.");

        T best = e.Current;
        K bestKey = selector(best);

        while (e.MoveNext())
        {
            T item = e.Current;
            K key = selector(item);

            if (comparer.Compare(key, bestKey) > 0)
            {
                best = item;
                bestKey = key;
            }
        }

        return best;
    }
}
