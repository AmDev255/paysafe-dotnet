using System.Collections;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PaySafe;

/// <summary>One page of a cursor-paginated list. Enumerate it for its items; AutoPagingAsync walks every page.</summary>
public sealed class Page<T> : IEnumerable<T> where T : PaySafeObject
{
    private readonly Func<string, CancellationToken, Task<Page<T>>>? _next;

    internal Page(IReadOnlyList<T> data, bool hasMore, string? nextCursor, ApiResponse lastResponse, Func<string, CancellationToken, Task<Page<T>>>? next)
    {
        Data = data;
        HasMore = hasMore;
        NextCursor = nextCursor;
        LastResponse = lastResponse;
        _next = next;
    }

    public IReadOnlyList<T> Data { get; }

    public bool HasMore { get; }

    public string? NextCursor { get; }

    public ApiResponse LastResponse { get; }

    public int Count => Data.Count;

    public T this[int index] => Data[index];

    /// <summary>The following page, or null when this was the last one.</summary>
    public async Task<Page<T>?> NextPageAsync(CancellationToken cancellationToken = default)
    {
        if (!HasMore || NextCursor == null || _next == null)
        {
            return null;
        }

        return await _next(NextCursor, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Every item on this page and all following pages, fetched lazily.</summary>
    public async IAsyncEnumerable<T> AutoPagingAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        Page<T>? page = this;
        while (page != null)
        {
            foreach (var item in page.Data)
            {
                yield return item;
            }

            page = await page.NextPageAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public IEnumerator<T> GetEnumerator() => Data.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    internal static Page<T> FromResponse(ApiResponse response, Func<string, CancellationToken, Task<Page<T>>>? next)
    {
        var root = response.JsonObject();
        var items = new List<T>();
        if (root?["data"] is JsonArray array)
        {
            foreach (var element in array)
            {
                if (element is JsonObject obj)
                {
                    var model = Support.DecodeNode<T>(obj, response);
                    model.LastResponse = response;
                    items.Add(model);
                }
            }
        }

        var hasMore = root?["has_more"] is JsonValue hm && hm.TryGetValue<bool>(out var b) && b;
        var cursor = root?["next_cursor"] is JsonValue nc && nc.TryGetValue<string>(out var c) ? c : null;
        return new Page<T>(items, hasMore, cursor, response, next);
    }
}
