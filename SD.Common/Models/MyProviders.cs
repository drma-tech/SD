using SD.Common.Core.Types;

namespace SD.Common.Models;

public class MyProviders(string? id) : MainDocument(new MainIdentity(MainType.MyProvider, id))
{
    public ISet<MyProvidersItem> Items { get; set; } = new HashSet<MyProvidersItem>();

    public void AddItem(ISet<MyProvidersItem> items)
    {
        foreach (var item in items) Items.Add(item);
    }

    public void RemoveItem(string? id)
    {
        Items.Remove(new MyProvidersItem(){ id = id });
    }

    protected override object?[] EqualityValues => [Id];
}

public class MyProvidersItem : EqualityBase<MyProvidersItem>
{
    public string? id { get; set; }
    public string? name { get; set; }
    public string? logo { get; set; }
    public Country? region { get; set; }

    protected override object?[] EqualityValues => [id];
}