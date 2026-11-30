using System.Collections.Generic;

namespace Game.Core
{
    public readonly struct PackOpenedEvent
    {
        public readonly string ZoneId;
        public readonly List<CardDefinition> DrawnCards;

        public PackOpenedEvent(string zoneId, List<CardDefinition> drawnCards)
        {
            ZoneId = zoneId;
            DrawnCards = drawnCards;
        }
    }
}