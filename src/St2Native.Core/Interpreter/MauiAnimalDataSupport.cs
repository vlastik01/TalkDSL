namespace St2Native.Core.Interpreter;

/// <summary>
/// ControlGallery <c>AnimalData.All</c> seed for CarouselView / CollectionView / IndicatorView.
/// Dict keys match MAUI <c>Animal</c> bindings (<c>Name</c>/<c>Location</c>/<c>Details</c>/<c>Image</c>).
/// </summary>
internal static class MauiAnimalDataSupport
{
    public static List<object?> AnimalsAsList()
    {
        return
        [
            Animal("Monkey", "Africa, Asia & the Americas", "monkey.png",
                "There are more than 260 species of monkeys. Old World monkeys live in Africa and Asia, and New World monkeys from southern Mexico to South America."),
            Animal("Gorilla", "Central Africa", "gorilla.png",
                "Gorillas are the largest living primates. They live in family groups led by a dominant adult male, known as a silverback."),
            Animal("Orangutan", "Borneo & Sumatra", "orangutan.png",
                "Orangutans spend most of their lives in trees, more than any other great ape. Their name comes from Malay words meaning \"person of the forest\"."),
            Animal("Lion", "Africa & India", "lion.png",
                "Lions live in social groups called prides. A lion's roar can be heard up to 8 kilometers away."),
            Animal("Tiger", "Asia", "tiger.png",
                "Tigers are the largest living cat species. Like fingerprints, no two tigers have the same pattern of stripes."),
            Animal("Elephant", "Africa & Asia", "elephant.png",
                "Elephants are the largest living land animals. They use their trunks to breathe, smell, drink, and pick things up."),
            Animal("Giraffe", "Africa", "giraffe.png",
                "Giraffes are the tallest living land animals. Despite their long necks, they have seven neck vertebrae, the same number as humans."),
            Animal("Zebra", "Africa", "zebra.png",
                "Every zebra has its own pattern of black and white stripes. Zebras live in herds and often graze alongside wildebeest."),
            Animal("Giant panda", "China", "panda.png",
                "Giant pandas eat almost nothing but bamboo, and can spend more than 12 hours a day eating it."),
            Animal("Koala", "Australia", "koala.png",
                "Koalas feed almost entirely on eucalyptus leaves, and sleep for up to 20 hours a day."),
            Animal("Polar bear", "The Arctic", "polar_bear.png",
                "Polar bears have black skin under their thick, translucent fur. They mainly hunt seals from the sea ice."),
            Animal("Penguin", "Southern Hemisphere", "penguin.png",
                "Penguins can't fly, but their flippers make them excellent swimmers. Almost all species live in the Southern Hemisphere."),
            Animal("Kangaroo", "Australia", "kangaroo.png",
                "Kangaroos are marsupials that carry their young, called joeys, in a pouch. They move by hopping on their powerful hind legs."),
            Animal("Sloth", "Central & South America", "sloth.png",
                "Sloths spend most of their lives hanging upside down in trees. They move so slowly that algae can grow in their fur."),
            Animal("Flamingo", "Africa, Asia, Europe & the Americas", "flamingo.png",
                "Flamingos get their pink color from pigments in the algae and shrimp they eat. They often rest standing on one leg."),
            Animal("Red fox", "Northern Hemisphere & Australia", "fox.png",
                "The red fox has the widest range of any wild carnivore. It lives across Europe, Asia, North America, and North Africa, and was introduced to Australia."),
        ];
    }

    private static Dictionary<object, object?> Animal(
        string name, string location, string image, string details)
        => new()
        {
            [new StSymbol("name")] = name,
            [new StSymbol("location")] = location,
            [new StSymbol("image")] = image,
            [new StSymbol("details")] = details,
        };
}
