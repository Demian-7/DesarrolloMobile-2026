using System.Collections.Generic;
using System.Linq;
using Game.Foundation;

namespace Game.Core
{
    public class BoardEvaluationService
    {
        private readonly IEventBus _eventBus;
        private readonly ZoneService _zoneService;
        private readonly GlobalUpgradeService _globalUpgrades;

        public BoardEvaluationService(IEventBus eventBus, ZoneService zoneService, GlobalUpgradeService globalUpgrades)
        {
            _eventBus = eventBus;
            _zoneService = zoneService;
            _globalUpgrades = globalUpgrades;

            _eventBus.Subscribe<BoardChangedEvent>(OnBoardChanged);
        }

        private void OnBoardChanged(BoardChangedEvent evt)
        {
            Zone targetZone = _zoneService.GetZone(evt.ZoneId);
            if (targetZone == null)
                return;

            BoardGenerationResult result = EvaluateBoard(targetZone.Board);

            _eventBus.Publish(new GenerationRateChangedEvent(evt.ZoneId, result.TotalRate));
        }

        public BoardGenerationResult EvaluateBoard(Board board)
        {
            var allCards = board.Cells.Values
                .Where(c => c.OccupiedCard != null)
                .Select(c => c.OccupiedCard)
                .ToList();

            foreach (var card in allCards)
            {
                card.BaseValue = CurrencyValue.Zero;
                card.EffectiveValue = CurrencyValue.Zero;
                card.IsResolved = false;
                card.ResolvedPass = -1;
            }

            var context = new BoardEvaluationContext(board, _globalUpgrades);
            var resolvedCards = new HashSet<CardInstance>();

            foreach (var card in allCards)
            {
                var flatEffects = card.GetEffects<FlatGenerationEffect>().ToList();
                if (flatEffects.Count > 0)
                {
                    CurrencyValue totalBase = CurrencyValue.Zero;
                    foreach (var flat in flatEffects)
                        totalBase += flat.Evaluate(context, card.CurrentCell.Coordinate);

                    card.BaseValue = totalBase;
                    card.EffectiveValue = context.FinalizeEffectiveValue(card.CurrentCell.Coordinate, card.BaseValue);

                    card.IsResolved = true;
                    card.ResolvedPass = 0;
                    resolvedCards.Add(card);
                }
            }

            int pass = 0;
            bool anyProgress = true;

            while (anyProgress)
            {
                anyProgress = false;

                bool localChanged = true;
                while (localChanged)
                {
                    localChanged = false;
                    pass++;
                    context.SnapshotForNextPass();

                    localChanged = TryResolvePass(board, context, allCards, resolvedCards, pass,
                        requireAllTargets: true, wideOnly: false);

                    if (!localChanged)
                    {
                        localChanged = TryResolvePass(board, context, allCards, resolvedCards, pass,
                            requireAllTargets: false, wideOnly: false);
                    }

                    if (localChanged)
                        anyProgress = true;
                }

                pass++;
                context.SnapshotForNextPass();

                bool wideChanged = TryResolvePass(board, context, allCards, resolvedCards, pass,
                    requireAllTargets: true, wideOnly: true);

                if (!wideChanged)
                {
                    wideChanged = TryResolvePass(board, context, allCards, resolvedCards, pass,
                        requireAllTargets: false, wideOnly: true);
                }

                if (wideChanged)
                    anyProgress = true;
            }

            foreach (var card in allCards.Where(c => !c.IsResolved))
            {
                card.EffectiveValue = context.FinalizeEffectiveValue(card.CurrentCell.Coordinate, card.BaseValue);
            }

            CurrencyValue totalRate = CurrencyValue.Zero;
            var perCellValues = new Dictionary<CellCoord, CurrencyValue>();

            foreach (var card in allCards)
            {
                totalRate += card.EffectiveValue;
                perCellValues[card.CurrentCell.Coordinate] = card.EffectiveValue;
            }

            return new BoardGenerationResult
            {
                TotalRate = totalRate,
                PerCellEffectiveValues = perCellValues
            };
        }

        private static bool TryResolvePass(
            Board board,
            BoardEvaluationContext context,
            List<CardInstance> allCards,
            HashSet<CardInstance> resolvedCards,
            int pass,
            bool requireAllTargets,
            bool wideOnly)
        {
            var candidates = new List<(CardInstance card, List<PercentageGenerationEffect> effects)>();

            foreach (var card in allCards)
            {
                if (card.IsResolved) continue;

                var percentageEffects = card.GetEffects<PercentageGenerationEffect>().ToList();
                if (percentageEffects.Count == 0) continue;

                bool isWideCard = percentageEffects.Any(p => IsWideInteraction(p.Interaction.Type));
                if (isWideCard != wideOnly)
                    continue;

                bool canResolve = requireAllTargets;
                bool hasAnyMatch = false;

                foreach (var percent in percentageEffects)
                {
                    var matchingTargets = board.ResolveInteraction(percent.Interaction, card.CurrentCell.Coordinate)
                        .Where(t => t.OccupiedCard != null && percent.Interaction.Matches(t.OccupiedCard.Definition))
                        .ToList();

                    if (matchingTargets.Count == 0)
                        continue;

                    hasAnyMatch = true;

                    if (percent.Mode == GenerationAggregationMode.FlatPerMatch)
                    {
                        if (!requireAllTargets) canResolve = true;
                        continue;
                    }

                    if (requireAllTargets)
                    {
                        if (!matchingTargets.All(t => context.TryGetEffectiveValue(t.Coordinate, out _)))
                        {
                            canResolve = false;
                            break;
                        }
                    }
                    else
                    {
                        if (matchingTargets.Any(t => context.TryGetEffectiveValue(t.Coordinate, out _)))
                        {
                            canResolve = true;
                            break;
                        }
                    }
                }

                if (canResolve && hasAnyMatch)
                {
                    candidates.Add((card, percentageEffects));
                }
            }

            if (candidates.Count == 0)
                return false;

            // In fallback passes (breaking cycles), only resolve the candidate(s) closest to (0,0)
            // so outer cards wait one pass and can read the inner card's resolved value.
            if (!requireAllTargets && candidates.Count > 1)
            {
                int minDist = candidates.Min(c => DistanceToOrigin(c.card.CurrentCell.Coordinate));
                candidates = candidates
                    .Where(c => DistanceToOrigin(c.card.CurrentCell.Coordinate) == minDist)
                    .ToList();
            }

            foreach (var (card, percentageEffects) in candidates)
            {
                CurrencyValue totalBase = CurrencyValue.Zero;
                foreach (var percent in percentageEffects)
                    totalBase += percent.Evaluate(context, card.CurrentCell.Coordinate);

                card.BaseValue = totalBase;
                card.EffectiveValue = context.FinalizeEffectiveValue(card.CurrentCell.Coordinate, card.BaseValue);

                card.IsResolved = true;
                card.ResolvedPass = pass;
                resolvedCards.Add(card);
            }

            return true;
        }

        private static int DistanceToOrigin(CellCoord coord)
            => (coord.X < 0 ? -coord.X : coord.X) + (coord.Y < 0 ? -coord.Y : coord.Y);

        private static bool IsWideInteraction(InteractionType type)
            => type == InteractionType.Row || type == InteractionType.Column || type == InteractionType.AllMap;
    }
}