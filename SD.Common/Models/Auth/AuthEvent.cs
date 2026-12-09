using SD.Common.Core.Types;

namespace SD.Common.Models.Auth;

public class AuthEvent(string id) : ColdDocument(new ColdIdentity(ColdType.Event, id))
{
    public string? UserId { get; set; } = id;

    public ISet<EventItem> Events { get; set; } = new HashSet<EventItem>();

    protected override object?[] EqualityValues => [Id];
}

public class EventItem(string? origin, string? description, string? ip) : EqualityBase<EventItem>
{
    public string? Origin { get; set; } = origin;
    public DateTimeOffset Date { get; set; } = DateTimeOffset.UtcNow;
    public string? Description { get; set; } = description;
    public string? Ip { get; set; } = ip;

    protected override object?[] EqualityValues => [Origin, Date];
}