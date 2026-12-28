namespace CoffeeCodex.Domain.Places;

public sealed class Place
{
    public Guid Id { get; set; }

    public string Slug { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>Other names, such as the Chinese one.</summary>
    public List<string> Aliases { get; set; } = [];

    /// <summary>Name, other names and chain in the form that typed searches are turned into.</summary>
    public string SearchText { get; set; } = string.Empty;

    public PlaceKind Kind { get; set; }

    public PlaceStatus Status { get; set; }

    public string AreaSlug { get; set; } = string.Empty;

    public string? ChainSlug { get; set; }

    public string? Address { get; set; }

    /// <summary>Null when the member who added the place did not give its position.</summary>
    public double? Latitude { get; set; }

    public double? Longitude { get; set; }

    /// <summary>The position is the middle of its street or building, from the address, and not the place itself.</summary>
    public bool IsStreetPosition { get; set; }

    /// <summary>Someone typed the position, maybe from another map, so the open list leaves it out.</summary>
    public bool IsTypedPosition { get; set; }

    /// <summary>For example "node/123"; null for places added by members.</summary>
    public string? OsmId { get; set; }

    public string? HoursText { get; set; }

    public Guid? CreatedByProfileId { get; set; }

    public Guid? ClaimedByProfileId { get; set; }

    /// <summary>What members usually pay here, the most reported drinks first.</summary>
    public List<UsualPrice> Prices { get; set; } = [];

    /// <summary>Members' rating of each drink here, for drinks that 3 people rated.</summary>
    public List<DrinkRating> Drinks { get; set; } = [];

    /// <summary>What people had here, and which drinks they say it serves.</summary>
    public List<DrinkServed> Served { get; set; } = [];

    /// <summary>Places that look the same, but a moderator says are not.</summary>
    public List<Guid> DifferentFrom { get; set; } = [];

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}

/// <param name="Score">From 0 to 10.</param>
public sealed record DrinkRating(Guid DrinkId, decimal Score, int Raters);

/// <summary>The middle half of what members paid, in ringgit.</summary>
public sealed record UsualPrice(string Drink, decimal Low, decimal High);

public enum PlaceKind
{
    Other = 0,
    Specialty = 1,
    Kopitiam = 2,
    Mamak = 3,
    ChainOutlet = 4,
}

public enum PlaceStatus
{
    Active = 0,
    Pending = 1,
    Closed = 2,
    Hidden = 3,
}
