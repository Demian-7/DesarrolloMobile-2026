using System;
using System.Collections.Generic;
using System.Linq;
using Game.Foundation;
using UnityEngine;

namespace Game.Core
{
    public class ZoneService
    {
        public string ActiveZoneId => _activeZoneId;
        
        private readonly IEventBus _eventBus;
        private readonly GlobalUpgradeService _globalUpgrades;
        private readonly Dictionary<string, Zone> _unlockedZones = new();
        private string _activeZoneId;

        public ZoneService(IEventBus eventBus, GlobalUpgradeService globalUpgrades)
        {
            _eventBus = eventBus;
            _globalUpgrades = globalUpgrades;
        }
        
        public bool IsZoneUnlocked(string zoneId) => _unlockedZones.ContainsKey(zoneId);

        public Zone GetZone(string zoneId) => _unlockedZones.TryGetValue(zoneId, out var zone) ? zone : null;

        public List<Zone> GetZonesToSimulate() 
        => _globalUpgrades.HasEffect<ConcurrentZoneSimulationEffect>()
        ? _unlockedZones.Values.ToList()
        : _unlockedZones.TryGetValue(_activeZoneId, out var active) ? new List<Zone> { active } : new List<Zone>();
        
        public void CreateAndActivateZone(ZoneDefinition definition)
        {
            ISlotPricingStrategy pricingStrategy = definition.Mode == BoardGenerationMode.Fixed
                ? new SequentialPricingStrategy(definition.Layout)
                : new DoublingPricingStrategy(definition.EndlessBasePrice, definition.EndlessPriceDoublingFactor);

            var zone = new Zone
            {
                ZoneId = definition.Id,
                Definition = definition,
                PricingStrategy = pricingStrategy
            };

            if (definition.Mode == BoardGenerationMode.Fixed)
            {
                if (definition.Layout == null || definition.Layout.UnlockSequence == null || definition.Layout.UnlockSequence.Count == 0)
                {
                    Debug.LogError($"[ZoneService] Zone '{definition.Id}' is Fixed mode but has an empty or null Layout.");
                    return;
                }

                foreach (var entry in definition.Layout.UnlockSequence)
                    zone.Board.AddCell(entry.Coordinate.X, entry.Coordinate.Y);

                zone.Board.UnlockCell(definition.Layout.UnlockSequence[0].Coordinate);
            }
            else
            {
                var origin = new CellCoord(0, 0);
                zone.Board.AddCell(origin.X, origin.Y);
                zone.Board.UnlockCell(origin);
                zone.Board.AddFrontierAround(origin);
            }

            if (definition.StartingCards != null && definition.StartingCards.Count > 0)
            {
                foreach (var cardDef in definition.StartingCards)
                {
                    if (cardDef != null)
                        zone.CardInventory.Add(new CardInstance(cardDef));
                }
            }

            _unlockedZones[zone.ZoneId] = zone;
            _eventBus.Publish(new ZoneUnlockedEvent(zone.ZoneId));

            TrySetActiveZone(zone.ZoneId);
        }

        public bool TrySetActiveZone(string zoneId)
        {
            if (!_unlockedZones.ContainsKey(zoneId) || _activeZoneId == zoneId)
                return false;

            _activeZoneId = zoneId;
            _eventBus.Publish(new ActiveZoneChangedEvent(_activeZoneId));
            return true;
        }

        public bool TryPlaceCardFromInventory(Zone zone, Guid cardInstanceId, CellCoord coord)
        {
            var card = zone.CardInventory.Find(c => c.InstanceId == cardInstanceId);
            if (card == null || !zone.Board.Cells.TryGetValue(coord, out Cell cell) || !cell.IsUnlocked)
                return false;

            if (cell.OccupiedCard != null)
            {
                CardInstance oldCard = cell.OccupiedCard;
        
                cell.OccupiedCard = null;
                oldCard.CurrentCell = null;
        
                zone.CardInventory.Add(oldCard);
        
                _eventBus.Publish(new CardRemovedFromBoardEvent(zone.ZoneId, oldCard.InstanceId, coord));
            }

            zone.CardInventory.Remove(card);
    
            cell.OccupiedCard = card;
            card.CurrentCell = cell;

            _eventBus.Publish(new CardPlacedEvent(zone.ZoneId, cardInstanceId, coord));
            _eventBus.Publish(new BoardChangedEvent(zone.ZoneId));
    
            return true;
        }
        
        public bool TryMoveCardOnBoard(Zone zone, CellCoord fromCoord, CellCoord toCoord)
        {
            if (!zone.Board.Cells.TryGetValue(fromCoord, out Cell fromCell) || fromCell.OccupiedCard == null) 
                return false;
    
            if (!zone.Board.Cells.TryGetValue(toCoord, out Cell toCell) || !toCell.IsUnlocked) 
                return false;

            CardInstance movingCard = fromCell.OccupiedCard;
            CardInstance targetCard = toCell.OccupiedCard;

            _eventBus.Publish(new CardRemovedFromBoardEvent(zone.ZoneId, movingCard.InstanceId, fromCoord));
            if (targetCard != null)
                _eventBus.Publish(new CardRemovedFromBoardEvent(zone.ZoneId, targetCard.InstanceId, toCoord));

            fromCell.OccupiedCard = targetCard;
            if (targetCard != null) targetCard.CurrentCell = fromCell;

            toCell.OccupiedCard = movingCard;
            movingCard.CurrentCell = toCell;

            _eventBus.Publish(new CardPlacedEvent(zone.ZoneId, movingCard.InstanceId, toCoord));
            if (targetCard != null)
                _eventBus.Publish(new CardPlacedEvent(zone.ZoneId, targetCard.InstanceId, fromCoord));

            _eventBus.Publish(new BoardChangedEvent(zone.ZoneId));
            return true;
        }
        
        public bool TryPickUpCard(Zone zone, CellCoord coord)
        {
            if (!zone.Board.Cells.TryGetValue(coord, out Cell cell) || cell.OccupiedCard == null)
                return false;

            CardInstance card = cell.OccupiedCard;

            cell.OccupiedCard = null;
            card.CurrentCell = null;

            zone.CardInventory.Add(card);

            _eventBus.Publish(new CardRemovedFromBoardEvent(zone.ZoneId, card.InstanceId, coord));
            _eventBus.Publish(new BoardChangedEvent(zone.ZoneId));

            return true;
        }

        public Zone RestoreZone(ZoneDefinition definition)
        {
            ISlotPricingStrategy pricingStrategy = definition.Mode == BoardGenerationMode.Fixed
                ? new SequentialPricingStrategy(definition.Layout)
                : new DoublingPricingStrategy(definition.EndlessBasePrice, definition.EndlessPriceDoublingFactor);

            var zone = new Zone
            {
                ZoneId = definition.Id,
                Definition = definition,
                PricingStrategy = pricingStrategy
            };

            if (definition.Mode == BoardGenerationMode.Fixed &&
                definition.Layout != null &&
                definition.Layout.UnlockSequence != null)
            {
                foreach (var entry in definition.Layout.UnlockSequence)
                    zone.Board.AddCell(entry.Coordinate.X, entry.Coordinate.Y);
            }

            _unlockedZones[zone.ZoneId] = zone;
            return zone;
        }
        
        public IReadOnlyCollection<Zone> GetAllUnlockedZones() => _unlockedZones.Values;
    }
}