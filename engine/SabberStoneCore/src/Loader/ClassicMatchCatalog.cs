using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Collections.Generic;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.Loader
{
    public sealed class InstalledClassicDefinitions
    {
        // The launch collectibles in the bundled Core, Expert and Hall of Fame definitions end at DBF 1754.
        // This stable ledger allows an old save to be validated even on a fresh install without Classic assets.
        public static IEnumerable<Card> CollectionLedger() => Cards.All.Where(c => c.Collectible && c.AssetId > 0 &&
            c.AssetId <= 1754 && c.Type != CardType.HERO && (c.Set == CardSet.CORE || c.Set == CardSet.EXPERT1 || c.Set == CardSet.HOF))
            .Select(c => new Card("VAN_" + c.Id, 0, new[] {
                new Tag(GameTag.CARDTYPE, (int)c.Type), new Tag(GameTag.CLASS, (int)c.Class),
                new Tag(GameTag.COLLECTIBLE, 1), new Tag(GameTag.CARD_SET, (int)CardSet.VANILLA),
                new Tag(GameTag.RARITY, (int)ClassicRarity(c))
            }, new Dictionary<PlayReq, int>(), Array.Empty<string>(), Array.Empty<Tag>()));

        // Keep launch rarities where the corresponding Wild printing has since changed.
        private static Rarity ClassicRarity(Card card) => card.Id switch
        {
            "CS2_235" or "CS2_236" => Rarity.COMMON,
            "DS1_184" => Rarity.FREE,
            _ => card.Rarity
        };

        private readonly XElement root = new XElement("ClassicCatalog", new XAttribute("schema", 2));
        private readonly Dictionary<int, XElement> rows = new Dictionary<int, XElement>();

        public void AddCard(int dbf, string id, string name, string text)
        {
            var entity = new XElement("Entity", new XAttribute("CardID", id), new XAttribute("ID", dbf));
            rows.Add(dbf, entity);
            root.Add(entity);
            AddText(entity, 185, name);
            AddText(entity, 184, text);
            AddTag(dbf, 183, id == "VAN_NEW1_029e" ? 3 : 1646, false);
        }

        public void AddTag(int dbf, int tag, int value, bool reference)
        {
            if (rows.TryGetValue(dbf, out var entity))
                entity.Add(new XElement(reference ? "ReferencedTag" : "Tag", new XAttribute("enumID", tag),
                    new XAttribute("value", value)));
        }

        public void Install() => ClassicMatchCatalog.SetInstalledCatalog(Complete());

        public static string InstallPinned(string cacheFolder, Func<string, int, bool> installed, Func<InstalledClassicDefinitions> readInstalled)
            => PinnedClassicCatalog.Install(cacheFolder, installed, () => readInstalled().Complete());

        private XDocument Complete()
        {
            foreach (var row in rows) {
                string id = (string)row.Value.Attribute("CardID");
                if ((id == "VAN_EX1_170" || id == "VAN_EX1_522") &&
                    !row.Value.Elements("Tag").Any(t => (int)t.Attribute("enumID") == 363))
                    AddTag(row.Key, 363, 1, false);
            }
            return new XDocument(root);
        }

        public static void InstallCache(string path, Func<string, int, bool> installed)
        {
            var doc = ClassicMatchCatalog.ReadCache(path);
            CheckInstalledIds(doc, installed);
            ClassicMatchCatalog.SetInstalledCatalog(doc);
        }

        public static void InstallPinnedCache(string path, Func<string, int, bool> installed)
        {
            var doc = ClassicMatchCatalog.ReadPinnedCache(path);
            CheckInstalledIds(doc, installed);
            ClassicMatchCatalog.SetInstalledCatalog(doc);
        }

        internal static void CheckInstalledIds(XDocument doc, Func<string, int, bool> installed)
        {
            if (!doc.Root.Elements("Entity").All(e => installed((string)e.Attribute("CardID"), (int)e.Attribute("ID"))))
                throw new InvalidDataException("Classic cache does not match the installed client.");
        }

        public static void Disable() => ClassicMatchCatalog.Disable();

        private static void AddText(XElement entity, int tag, string text)
        {
            if (!string.IsNullOrEmpty(text))
                entity.Add(new XElement("Tag", new XAttribute("enumID", tag), new XAttribute("type", "String"), text));
        }
    }

    internal static class ClassicMatchCatalog
    {
        private static readonly Lazy<XDocument> Document = new Lazy<XDocument>(Read);
        private static readonly Lazy<HashSet<string>> Ids = new Lazy<HashSet<string>>(() => new HashSet<string>(
            Document.Value.Root.Elements("Entity").Select(e => (string)e.Attribute("CardID")), StringComparer.Ordinal));
        internal static bool Contains(string id) => Ids.Value.Contains(id);

        private static XDocument installed;
        private static Card[] prepared;

        internal static void SetInstalledCatalog(XDocument catalog)
        {
            if (Document.IsValueCreated)
                throw new InvalidOperationException("The engine loaded cards before the installed catalog was ready.");
            var cards = Validate(catalog);
            if (!cards.Any(c => c.Id == "VAN_EX1_tk9"))
                throw new InvalidDataException("Missing Classic Force of Nature token.");
            prepared = cards;
            installed = catalog;
        }

        internal static void Disable()
        {
            if (Document.IsValueCreated) return;
            prepared = Array.Empty<Card>();
            installed = new XDocument(new XElement("ClassicCatalog"));
        }

        private static XDocument Read()
        {
            if (installed != null) return installed;
            string path = Environment.GetEnvironmentVariable("SOLOSTONE_CLASSIC_MATCH_CACHE");
            if (string.IsNullOrEmpty(path)) return new XDocument(new XElement("ClassicCatalog"));
            return ReadPinnedCache(path);
        }

        internal static XDocument ReadPinnedCache(string path) => PinnedClassicCatalog.RequirePin(ReadCache(path));

        internal static XDocument ReadCache(string path)
        {
            var doc = XDocument.Load(path);
            if (doc.Root?.Name != "ClassicCatalog")
                throw new InvalidDataException("Unsupported Classic match catalog.");
            switch ((string)doc.Root.Attribute("schema"))
            {
                case "2": return doc;
                case "3": return ClassicFactsOverlay.Expand(doc.Root);
                default: throw new InvalidDataException("Unsupported Classic match catalog.");
            }
        }

        internal static Card[] Load()
        {
            if (Ids.Value.Count == 0) return Array.Empty<Card>();
            return prepared ?? Validate(Document.Value);
        }

        internal static Card[] Validate(XDocument document)
        {
            var cards = CardLoader.LoadDefinitions(document, overlay: true);
            if (cards.Length != 503 || cards.Select(c => c.AssetId).Distinct().Count() != 503 || cards.Select(c => c.Id).Distinct().Count() != 503 || cards.Count(c => c.Collectible) != 382 || cards.Any(c => !c.Id.StartsWith("VAN_", StringComparison.Ordinal) ||
                c.Set != (c.Id == "VAN_NEW1_029e" ? CardSet.EXPERT1 : CardSet.VANILLA) || c.AssetId <= 0))
                throw new InvalidDataException("Invalid Classic match definition.");
            return cards;
        }

        private static readonly string[] HeroPowers = { "CS2_102", "CS2_049", "CS2_083b", "CS2_101", "DS1h_292", "CS2_017", "CS2_056", "CS2_034", "CS1h_001" };
        private static readonly string[] Upgrades = { "AT_132_WARRIOR", "AT_132_SHAMAN", "AT_132_ROGUE", "AT_132_PALADIN", "AT_132_HUNTER", "AT_132_DRUID", "AT_132_WARLOCK", "AT_132_MAGE", "AT_132_PRIEST" };

        internal static string BaseId(string classicId)
        {
            string id = classicId.Substring(4);
            for (int i = 0; i < HeroPowers.Length; i++)
            {
                string power = "HERO_0" + (i + 1) + "bp";
                if (id == power) return HeroPowers[i];
                if (id == power + "2") return Upgrades[i];
            }
            switch (id)
            {
                case "CS2_102_H3": return "CS2_102";
                case "EX1_tk9b": return "EX1_tk9";
                case "CS2_073_puzzle": return "CS2_073";
                case "CS2_103_Puzzle": return "CS2_103";
                case "CS2_103e2_Puzzle": return "CS2_103e2";
                default: return id;
            }
        }

        private static readonly Dictionary<string, Card> ScopedCards = new Dictionary<string, Card>(StringComparer.Ordinal);
        internal static IEnumerable<Card> ScopedDefinitions => ScopedCards.Values;
        internal static Card Resolve(Game game, Card card)
        {
            if (game?.FormatType != FormatType.FT_CLASSIC || card == null) return card;
            if (ScopedCards.TryGetValue(card.Id, out var variant)) return variant;
            if (Contains(card.Id)) return card;
            if (card.Id == "EX1_158t" && Contains("VAN_EX1_tk9")) return Cards.FromId("VAN_EX1_tk9");
            string id = "VAN_" + card.Id;
            if (Contains(id)) return ScopedCards.TryGetValue(id, out var scoped) ? scoped : Cards.FromId(id);
            for (int i = 0; i < HeroPowers.Length; i++)
            {
                string power = "VAN_HERO_0" + (i + 1) + "bp";
                if (card.Id == HeroPowers[i] && Contains(power)) return Cards.FromId(power);
                if (card.Id == Upgrades[i] && Contains(power + "2")) return Cards.FromId(power + "2");
            }
            return card;
        }

        internal static void Bind(Dictionary<string, Card> cards)
        {
            if (Ids.Value.Count == 0) return;
            foreach (string songId in new[] { "PRO_001a", "PRO_001b" })
            {
                var song = cards[songId].Clone();
                ClassicCardRules.Apply(song);
                ScopedCards[songId] = song;
            }
            foreach (var id in Ids.Value)
            {
                var card = cards[id];
                // The embedded Ysera remains shared with existing non-Classic scripted encounters.
                if (id == "VAN_EX1_572" && card.Implemented) {
                    card = card.Clone();
                    ScopedCards[id] = card;
                }
                if (cards.TryGetValue(BaseId(id), out var original) && original.Implemented)
                {
                    card.UseBehaviourFrom(original);
                    PoweredUp.CopyFrom(original, card);
                    // The client exposes Overload as a keyword flag. The engine's scripted
                    // definition carries the number of crystals its resource action locks.
                    if (card.HasOverload && original.HasOverload)
                        card.Overload = original.Overload;
                }
                card.Entourage = card.Entourage.Select(member => Contains("VAN_" + member) ? "VAN_" + member : member).ToArray();
                ClassicCardRules.Apply(card);
                card.ExcludeFromLegacyRandomPools = true;
                if (card.Id == "VAN_EX1_571")
                    card.Power = new Power { PowerTask = new SummonTask(card: cards["VAN_EX1_tk9b"], amount: 3) };
                if (card.Id == "VAN_EX1_tk9b")
                    card.Power = new Power { Trigger = new Trigger(TriggerType.TURN_END) {
                        SingleTask = new DestroyTask(EntityType.SOURCE) } };
            }
        }
    }
}
