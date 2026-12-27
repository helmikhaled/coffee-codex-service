using System.Security.Cryptography;
using System.Text;
using CoffeeCodex.Domain.Places;

namespace CoffeeCodex.Application.Places;

/// <summary>
/// The areas, chains, drinks and place tags. They change only with a new version of the app, so they are not in storage.
/// Cups and phones remember drinks by an id made from the slug, and places remember their area's slug, so keep the names.
/// </summary>
public static class StartingLists
{
    /// <summary>The position is from OpenStreetMap and only puts imported places in their nearest area.</summary>
    public sealed record AreaItem(string Name, string State, double Latitude, double Longitude, string? Parent = null)
    {
        public string Slug { get; } = SearchText.Slug(Name);
    }

    /// <param name="NameStarts">How the chain's outlets are named on the map, as <see cref="SearchText"/> writes them.</param>
    public sealed record ChainItem(string Slug, string Name, string[] NameStarts);

    /// <param name="AboutEn">What it is, in a few words.</param>
    public sealed record DrinkItem(string Name, DrinkCategory Category, string AboutEn, string AboutMs, string[] Aliases)
    {
        public string Slug => SearchText.Slug(Name);
    }

    /// <param name="Words">How people write it, as <see cref="SearchText"/> writes it.</param>
    public sealed record AddOnItem(AddOn Id, AddOnGroup Group, string[] Words);

    public sealed record PlaceTagItem(string Slug, string LabelEn, string LabelMs);

    /// <summary>The same id for the same list and slug everywhere.</summary>
    public static Guid IdFor(string list, string slug) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"{list}/{slug}")).AsSpan(0, 16), bigEndian: true);

    public static string AreaName(string slug) => FindArea(slug)?.Name ?? string.Empty;

    public static AreaItem? FindArea(string? slug) => Areas.FirstOrDefault(area => area.Slug == slug);

    public static IReadOnlyList<Drink> AllDrinks => AllDrinksOnce.Value;

    /// <summary>The drink with the longest name in the first text that has one, such as "Dirty Latte" in "My Dirty Latte".</summary>
    public static Drink? FindDrink(params IEnumerable<string?> texts) => texts
        .Select(text => $" {SearchText.From(text)} ")
        .Select(text => AllDrinks
            .Select(drink => (Drink: drink, Length: drink.Aliases.Prepend(drink.Name)
                .Select(name => SearchText.From(name))
                .Where(name => text.Contains($" {name} ", StringComparison.Ordinal))
                .Select(name => name.Length)
                .DefaultIfEmpty()
                .Max()))
            .Where(match => match.Length > 0)
            .OrderByDescending(match => match.Length)
            .Select(match => match.Drink)
            .FirstOrDefault())
        .FirstOrDefault(drink => drink is not null);

    /// <summary>
    /// Reads a typed drink such as "iced oat dirty latte": the drink, and what was added to it.
    /// Null when it is not on the list.
    /// </summary>
    public static (Drink Drink, IReadOnlyList<AddOn> AddOns)? Read(string? typed)
    {
        var text = SearchText.From(typed);
        var addOns = new List<AddOn>();
        if (FindNamed(text) is { } named)
        {
            return (named, addOns);
        }

        foreach (var addOn in AddOns)
        {
            // "Kopi less sweet" and "latte with oat milk" too, wherever the words are.
            var rest = addOn.Words.Select(word => Without(text, word)).FirstOrDefault(rest => rest != text);
            if (rest is null || addOns.Exists(other => GroupOf(other) == addOn.Group))
            {
                continue;
            }

            text = rest;
            addOns.Add(addOn.Id);
            if (FindNamed(text) is { } drink)
            {
                return (drink, addOns);
            }
        }

        return null;
    }

    /// <summary>Whether everything is known, with at most one of each group, such as one kind of milk.</summary>
    public static bool AreValid(IReadOnlyList<AddOn> addOns) =>
        addOns.All(Enum.IsDefined) && addOns.Select(GroupOf).Distinct().Count() == addOns.Count;

    private static AddOnGroup GroupOf(AddOn addOn) => AddOns.First(item => item.Id == addOn).Group;

    private static Drink? FindNamed(string text) =>
        AllDrinks.FirstOrDefault(drink => SearchText.From(drink.Name) == text)
        ?? AllDrinks.FirstOrDefault(drink => drink.Aliases.Any(alias => SearchText.From(alias) == text));

    private static string Without(string text, string word)
    {
        var rest = $" {text} ".Replace($" {word} ", " ", StringComparison.Ordinal);
        return rest.Trim() == text ? text : rest.Replace(" with ", " ", StringComparison.Ordinal).Trim();
    }

    // On first use, as the lists below must be ready.
    private static readonly Lazy<IReadOnlyList<Drink>> AllDrinksOnce = new(MakeDrinks);

    private static IReadOnlyList<Drink> MakeDrinks() => Drinks
        .Select(drink => new Drink(
            IdFor("drink", drink.Slug),
            drink.Slug,
            drink.Name,
            drink.Category,
            drink.AboutEn,
            drink.AboutMs,
            drink.Aliases,
            SearchText.From([drink.Name, .. drink.Aliases])))
        .ToList();

    public static IReadOnlyList<AreaItem> Areas { get; } =
    [
        new("Kuala Lumpur", "Kuala Lumpur", 3.148, 101.695),
        new("Bangsar", "Kuala Lumpur", 3.131, 101.669, "kuala-lumpur"),
        new("Bangsar South", "Kuala Lumpur", 3.111, 101.665, "kuala-lumpur"),
        new("Mont Kiara", "Kuala Lumpur", 3.17, 101.652, "kuala-lumpur"),
        new("Sri Hartamas", "Kuala Lumpur", 3.162, 101.65, "kuala-lumpur"),
        new("TTDI", "Kuala Lumpur", 3.146, 101.624, "kuala-lumpur"),
        new("Bukit Damansara", "Kuala Lumpur", 3.152, 101.658, "kuala-lumpur"),
        new("Bukit Bintang", "Kuala Lumpur", 3.147, 101.709, "kuala-lumpur"),
        new("KLCC", "Kuala Lumpur", 3.158, 101.712, "kuala-lumpur"),
        new("Chow Kit", "Kuala Lumpur", 3.165, 101.699, "kuala-lumpur"),
        new("Brickfields", "Kuala Lumpur", 3.129, 101.685, "kuala-lumpur"),
        new("Pudu", "Kuala Lumpur", 3.134, 101.715, "kuala-lumpur"),
        new("Cheras", "Kuala Lumpur", 3.099, 101.737, "kuala-lumpur"),
        new("Taman Desa", "Kuala Lumpur", 3.103, 101.685, "kuala-lumpur"),
        new("Sri Petaling", "Kuala Lumpur", 3.068, 101.693, "kuala-lumpur"),
        new("Bukit Jalil", "Kuala Lumpur", 3.053, 101.68, "kuala-lumpur"),
        new("Sungai Besi", "Kuala Lumpur", 3.065, 101.711, "kuala-lumpur"),
        new("Kepong", "Kuala Lumpur", 3.214, 101.635, "kuala-lumpur"),
        new("Desa ParkCity", "Kuala Lumpur", 3.186, 101.632, "kuala-lumpur"),
        new("Segambut", "Kuala Lumpur", 3.187, 101.664, "kuala-lumpur"),
        new("Sentul", "Kuala Lumpur", 3.177, 101.69, "kuala-lumpur"),
        new("Setapak", "Kuala Lumpur", 3.198, 101.714, "kuala-lumpur"),
        new("Wangsa Maju", "Kuala Lumpur", 3.202, 101.74, "kuala-lumpur"),
        new("Setiawangsa", "Kuala Lumpur", 3.183, 101.745, "kuala-lumpur"),
        new("Petaling Jaya", "Selangor", 3.099, 101.645),
        new("SS2", "Selangor", 3.117, 101.621, "petaling-jaya"),
        new("Damansara Utama", "Selangor", 3.138, 101.623, "petaling-jaya"),
        new("Damansara Jaya", "Selangor", 3.126, 101.618, "petaling-jaya"),
        new("Kota Damansara", "Selangor", 3.154, 101.594, "petaling-jaya"),
        new("Mutiara Damansara", "Selangor", 3.16, 101.609, "petaling-jaya"),
        new("Bandar Utama", "Selangor", 3.143, 101.611, "petaling-jaya"),
        new("Ara Damansara", "Selangor", 3.114, 101.58, "petaling-jaya"),
        new("Kelana Jaya", "Selangor", 3.104, 101.597, "petaling-jaya"),
        new("Subang Jaya", "Selangor", 3.051, 101.582),
        new("Bandar Sunway", "Selangor", 3.071, 101.609, "subang-jaya"),
        new("Puchong", "Selangor", 3.034, 101.617),
        new("Bandar Kinrara", "Selangor", 3.046, 101.646, "puchong"),
        new("Shah Alam", "Selangor", 3.074, 101.519),
        new("Setia Alam", "Selangor", 3.108, 101.462, "shah-alam"),
        new("Kota Kemuning", "Selangor", 3.005, 101.536, "shah-alam"),
        new("Klang", "Selangor", 3.045, 101.445),
        new("Port Klang", "Selangor", 3.003, 101.397, "klang"),
        new("Kajang", "Selangor", 2.995, 101.79),
        new("Bandar Baru Bangi", "Selangor", 2.96, 101.759),
        new("Semenyih", "Selangor", 2.947, 101.846),
        new("Seri Kembangan", "Selangor", 3.034, 101.706),
        new("Balakong", "Selangor", 3.029, 101.747),
        new("Ampang", "Selangor", 3.128, 101.754),
        new("Gombak", "Selangor", 3.233, 101.715),
        new("Batu Caves", "Selangor", 3.237, 101.683),
        new("Selayang", "Selangor", 3.254, 101.654),
        new("Rawang", "Selangor", 3.32, 101.577),
        new("Sungai Buloh", "Selangor", 3.21, 101.55),
        new("Puncak Alam", "Selangor", 3.234, 101.426),
        new("Kapar", "Selangor", 3.138, 101.373),
        new("Cyberjaya", "Selangor", 2.934, 101.646),
        new("Dengkil", "Selangor", 2.868, 101.676),
        new("Sepang", "Selangor", 2.801, 101.709),
        new("Banting", "Selangor", 2.803, 101.496),
        new("Putrajaya", "Putrajaya", 2.918, 101.684),
    ];

    public static IReadOnlyList<ChainItem> Chains { get; } =
    [
        new("zus-coffee", "ZUS Coffee", ["zus coffee"]),
        new("starbucks", "Starbucks", ["starbucks"]),
        new("coffee-bean", "The Coffee Bean & Tea Leaf", ["the coffee bean", "coffee bean"]),
        new("oldtown", "OldTown White Coffee", ["oldtown", "old town white coffee"]),
        new("luckin", "Luckin Coffee", ["luckin"]),
        new("kopi-kenangan", "Kopi Kenangan", ["kopi kenangan", "kenangan coffee"]),
        new("gigi-coffee", "Gigi Coffee", ["gigi coffee"]),
        new("tealive", "Tealive", ["tealive"]),
        new("bask-bear", "Bask Bear Coffee", ["bask bear"]),
        new("richiamo", "Richiamo Coffee", ["richiamo"]),
        new("san-francisco-coffee", "San Francisco Coffee", ["san francisco coffee"]),
        new("hwc-coffee", "HWC Coffee", ["hwc"]),
        new("hometown-hainan", "Hometown Hainan Coffee", ["hometown hainan"]),
        new("mccafe", "McCafé", ["mccafe"]),
        new("dunkin", "Dunkin'", ["dunkin"]),
        new("gloria-jeans", "Gloria Jean's", ["gloria jeans"]),
        new("arabica", "% Arabica", ["arabica"]),
        new("tim-hortons", "Tim Hortons", ["tim hortons"]),
        new("costa", "Costa Coffee", ["costa coffee"]),
        new("papparich", "PappaRich", ["papparich", "pappa rich", "papa rich"]),
        new("kluang-station", "Kluang Station", ["kluang station"]),
        new("chagee", "Chagee", ["chagee"]),
        new("mixue", "Mixue", ["mixue"]),
        new("chatime", "Chatime", ["chatime"]),
        new("gong-cha", "Gong Cha", ["gong cha"]),
        new("the-alley", "The Alley", ["the alley"]),
    ];

    /// <summary>
    /// What a drink can be ordered with. It never makes another drink, so an iced oat latte is rated as a latte.
    /// The words come in the order in which they are taken off a typed name.
    /// </summary>
    public static IReadOnlyList<AddOnItem> AddOns { get; } =
    [
        new(AddOn.Iced, AddOnGroup.Temperature, ["iced", "ice", "peng", "ais", "sejuk", "cold"]),
        new(AddOn.Hot, AddOnGroup.Temperature, ["hot", "panas"]),
        new(AddOn.LessSweet, AddOnGroup.Sweetness, ["kurang manis", "less sweet", "less sugar", "siu dai"]),
        new(AddOn.NoSugar, AddOnGroup.Sweetness, ["kosong", "tanpa gula", "no sugar", "sugar free"]),
        new(AddOn.ExtraShot, AddOnGroup.Shot, ["extra shot", "double shot"]),
        new(AddOn.OatMilk, AddOnGroup.Milk, ["oat milk", "oatmilk", "oat"]),
        new(AddOn.SoyMilk, AddOnGroup.Milk, ["soy milk", "soya milk", "soy", "soya"]),
        new(AddOn.AlmondMilk, AddOnGroup.Milk, ["almond milk", "almond"]),
        new(AddOn.CoconutMilk, AddOnGroup.Milk, ["coconut milk", "coconut"]),
        new(AddOn.SaltedCaramel, AddOnGroup.Flavour, ["salted caramel", "sea salt"]),
        new(AddOn.Caramel, AddOnGroup.Flavour, ["caramel"]),
        new(AddOn.Vanilla, AddOnGroup.Flavour, ["vanilla"]),
        new(AddOn.Hazelnut, AddOnGroup.Flavour, ["hazelnut"]),
        new(AddOn.Pistachio, AddOnGroup.Flavour, ["pistachio"]),
        new(AddOn.GulaMelaka, AddOnGroup.Flavour, ["gula melaka", "gula apong", "palm sugar"]),
        new(AddOn.Boba, AddOnGroup.Topping, ["boba", "pearls", "pearl"]),
        new(AddOn.ExtraMilo, AddOnGroup.Topping, ["dinosaur", "dino", "extra milo"]),
    ];

    public static IReadOnlyList<DrinkItem> Drinks { get; } =
    [
        new("Espresso", DrinkCategory.Black, "Short, strong shot", "Satu shot pekat", ["single espresso", "double espresso", "double shot"]),
        new("Americano", DrinkCategory.Black, "Espresso and water", "Espresso dan air", ["long black", "hot americano"]),
        new("Orange Americano", DrinkCategory.Black, "Espresso over orange juice", "Espresso atas jus oren", ["citrus americano", "americano orange", "americano sunrise"]),
        new("Coconut Americano", DrinkCategory.Black, "Espresso over coconut water", "Espresso atas air kelapa", ["coconut water americano"]),
        new("Espresso Tonic", DrinkCategory.Black, "Espresso over tonic water", "Espresso atas air tonik", ["coffee tonic"]),
        new("Shakerato", DrinkCategory.Black, "Espresso shaken with ice", "Espresso digoncang dengan ais", ["caffe shakerato", "shaken espresso"]),
        new("Pour Over", DrinkCategory.Black, "Filtered by hand", "Ditapis dengan tangan", ["v60", "filter coffee", "hand brew", "drip coffee"]),
        new("AeroPress", DrinkCategory.Black, "Pressed through a filter", "Ditekan melalui penapis", []),
        new("Batch Brew", DrinkCategory.Black, "Filter coffee by the pot", "Kopi tapis satu teko", ["brewed coffee", "coffee of the day"]),
        new("Cold Brew", DrinkCategory.Black, "Steeped cold for hours", "Direndam sejuk berjam-jam", ["nitro cold brew", "nitro"]),
        new("Espresso Macchiato", DrinkCategory.EspressoMilk, "Espresso with a spoon of foam", "Espresso dengan sesudu buih", ["macchiato"]),
        new("Cortado", DrinkCategory.EspressoMilk, "Espresso and a little warm milk", "Espresso dan sedikit susu suam", ["gibraltar"]),
        new("Piccolo", DrinkCategory.EspressoMilk, "A small, strong latte", "Latte kecil yang pekat", ["piccolo latte"]),
        new("Magic", DrinkCategory.EspressoMilk, "Double ristretto and steamed milk", "Ristretto berganda dan susu stim", ["magic coffee"]),
        new("Flat White", DrinkCategory.EspressoMilk, "Espresso and silky milk", "Espresso dan susu halus", []),
        new("Latte", DrinkCategory.EspressoMilk, "Espresso and plenty of milk", "Espresso dan banyak susu", ["cafe latte", "caffe latte"]),
        new("Cappuccino", DrinkCategory.EspressoMilk, "Espresso and thick foam", "Espresso dan buih tebal", ["capp"]),
        new("Mocha", DrinkCategory.EspressoMilk, "Latte with chocolate", "Latte dengan coklat", ["cafe mocha"]),
        new("Dirty Latte", DrinkCategory.EspressoMilk, "Hot espresso over cold milk", "Espresso panas atas susu sejuk", ["dirty", "dirty coffee"]),
        new("Spanish Latte", DrinkCategory.EspressoMilk, "Latte with condensed milk", "Latte dengan susu pekat", []),
        new("Caramel Macchiato", DrinkCategory.EspressoMilk, "Vanilla milk, espresso, caramel", "Susu vanila, espresso, karamel", []),
        new("Affogato", DrinkCategory.EspressoMilk, "Espresso over ice cream", "Espresso atas aiskrim", []),
        new("Vietnamese Coffee", DrinkCategory.EspressoMilk, "Drip coffee and condensed milk", "Kopi titis dan susu pekat", ["ca phe sua da", "vietnamese drip", "vietnamese latte"]),
        new("Coffee Frappe", DrinkCategory.EspressoMilk, "Coffee blended with ice", "Kopi dikisar dengan ais", ["frappe", "frappuccino", "ice blended coffee", "ice blended", "java chip"]),
        new("Kopi", DrinkCategory.Kopitiam, "Coffee with condensed milk", "Kopi dengan susu pekat", ["kopi susu", "kopi tarik", "pulled coffee"]),
        new("Kopi O", DrinkCategory.Kopitiam, "Black coffee with sugar", "Kopi hitam dengan gula", ["kopi hitam", "black kopi"]),
        new("Kopi C", DrinkCategory.Kopitiam, "Coffee with evaporated milk", "Kopi dengan susu cair", ["kopi si", "kopi evaporated milk"]),
        new("Kopi C Special", DrinkCategory.Kopitiam, "Coffee, milk and gula melaka in layers", "Kopi, susu dan gula melaka berlapis", ["kopi c peng special", "three layer coffee"]),
        new("White Coffee", DrinkCategory.Kopitiam, "Lightly roasted and creamy", "Sangrai ringan dan berkrim", ["ipoh white coffee", "kopi putih", "bai kafei"]),
        new("Hainan Coffee", DrinkCategory.Kopitiam, "The kopitiam's own Hainan brew", "Bancuhan Hainan kopitiam", ["kopi hainan", "hainanese coffee"]),
        new("Cham", DrinkCategory.Kopitiam, "Coffee mixed with tea", "Kopi campur teh", ["kopi cham", "yuen yeung", "yuanyang", "coffee tea"]),
        new("Kopi Gu You", DrinkCategory.Kopitiam, "Coffee with butter", "Kopi dengan mentega", ["butter coffee", "kopi butter"]),
        new("Nescafé Tarik", DrinkCategory.Kopitiam, "Instant coffee, pulled", "Kopi segera, ditarik", ["nescafe"]),
        new("Teh Tarik", DrinkCategory.Tea, "Tea with condensed milk", "Teh dengan susu pekat", ["pulled tea", "teh"]),
        new("Teh O", DrinkCategory.Tea, "Black tea with sugar", "Teh kosong susu dengan gula", ["black tea"]),
        new("Teh C", DrinkCategory.Tea, "Tea with evaporated milk", "Teh dengan susu cair", ["teh si"]),
        new("Teh C Special", DrinkCategory.Tea, "Tea, milk and gula melaka in layers", "Teh, susu dan gula melaka berlapis", ["three layer tea", "teh c peng special"]),
        new("Teh O Limau", DrinkCategory.Tea, "Black tea with lime", "Teh O dengan limau", ["teh o ais limau", "lemon tea", "teh limau"]),
        new("Chai Latte", DrinkCategory.Tea, "Spiced tea with milk", "Teh berempah dengan susu", ["chai", "masala chai", "teh masala", "masala tea"]),
        new("Milk Tea", DrinkCategory.Tea, "Tea shop milk tea", "Teh susu kedai teh", ["bubble milk tea", "bubble tea", "pearl milk tea", "boba", "earl grey milk tea", "earl grey latte"]),
        new("Fruit Tea", DrinkCategory.Tea, "Tea with fruit", "Teh dengan buah", []),
        new("Matcha Latte", DrinkCategory.Matcha, "Matcha with milk", "Matcha dengan susu", ["matcha", "green tea latte"]),
        new("Dirty Matcha", DrinkCategory.Matcha, "Matcha latte with espresso", "Matcha latte dengan espresso", ["matcha espresso", "matcha latte with espresso"]),
        new("Strawberry Matcha", DrinkCategory.Matcha, "Matcha, milk and strawberry", "Matcha, susu dan strawberi", ["strawberry matcha latte"]),
        new("Coconut Matcha", DrinkCategory.Matcha, "Matcha over coconut water", "Matcha atas air kelapa", ["matcha coconut water"]),
        new("Hojicha Latte", DrinkCategory.Other, "Roasted green tea with milk", "Teh hijau panggang dengan susu", ["hojicha"]),
        new("Chocolate", DrinkCategory.Other, "Chocolate with milk", "Coklat dengan susu", ["hot chocolate", "cocoa"]),
        new("Milo", DrinkCategory.Other, "Malted chocolate", "Minuman coklat malt", []),
    ];

    /// <summary>No halal tag: a wrong crowd vote could mislead people, so that waits for the official listing.</summary>
    public static IReadOnlyList<PlaceTagItem> PlaceTags { get; } =
    [
        new("wifi", "Good Wi-Fi", "Wi-Fi laju"),
        new("power", "Power sockets", "Ada soket kuasa"),
        new("work", "Good for working", "Sesuai untuk kerja"),
        new("quiet", "Quiet", "Suasana tenang"),
        new("groups", "Good for groups", "Sesuai beramai-ramai"),
        new("late", "Open late", "Buka hingga lewat malam"),
        new("parking", "Easy parking", "Senang parkir"),
        new("surau", "Surau nearby", "Surau berdekatan"),
        new("outdoor", "Outdoor seating", "Tempat duduk luar"),
        new("pets", "Pet friendly", "Mesra haiwan"),
        new("oat-milk", "Oat milk", "Ada susu oat"),
    ];
}
