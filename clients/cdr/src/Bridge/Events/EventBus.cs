using System;
using Moyu.Cdr.Bridge.DTO;

namespace Moyu.Cdr.Bridge.Events
{
    public sealed class EventBus
    {
        public event EventHandler<EventDto>? EventPublished;

        public void Publish(EventDto dto)
        {
            EventPublished?.Invoke(this, dto);
        }
    }
}
