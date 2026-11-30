namespace Game.Foundation
{
    public readonly struct UIPanelOpenedEvent
    {
        public readonly object Sender;
        
        public UIPanelOpenedEvent(object sender)
        {
            Sender = sender;
        }
    }
}