using Game.Foundation;

namespace Game.Core
{
    public interface ISlotPricingStrategy
    {
        CurrencyValue GetPrice(Board board, CellCoord coord);
        void OnPurchase(CellCoord coord);
    }

    public class SequentialPricingStrategy : ISlotPricingStrategy
    {
        private readonly BoardLayoutDefinition _layout;

        public SequentialPricingStrategy(BoardLayoutDefinition layout) => _layout = layout;

        public CurrencyValue GetPrice(Board board, CellCoord coord)
        {
            var entry = _layout.UnlockSequence.Find(e => e.Coordinate.Equals(coord));
            return entry != null ? entry.Price : CurrencyValue.Zero;
        }

        public void OnPurchase(CellCoord coord) { } // fixed price table, nothing to update
    }

    public class DoublingPricingStrategy : ISlotPricingStrategy
    {
        private readonly CurrencyValue _basePrice;
        private readonly float _doublingFactor;

        public DoublingPricingStrategy(CurrencyValue basePrice, float doublingFactor)
        {
            _basePrice = basePrice;
            _doublingFactor = doublingFactor;
        }

        public CurrencyValue GetPrice(Board board, CellCoord coord)
        {
            int unlockedCount = 0;
            foreach (var cell in board.Cells.Values)
            {
                if (cell.IsUnlocked)
                    unlockedCount++;
            }

            int purchases = unlockedCount > 1 ? unlockedCount - 1 : 0;

            CurrencyValue price = _basePrice;
            for (int i = 0; i < purchases; i++)
                price *= _doublingFactor;

            return price;
        }

        public void OnPurchase(CellCoord coord)
        { }
    }
}