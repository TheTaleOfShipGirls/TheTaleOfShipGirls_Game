# An order by date

A scenario can let a leader whom nobody plays order one thing by herself, from some day on and as soon as the rules allow it. It is meant for a friend's fleet that visits once its port is opened. [Plan](../plans/dated-orders.md), [ADR-0017](../adr/0017-orders-that-are-written.md).

- One new optional field in a save, `written`: which of them were carried out. An older build refuses a save that has it.
- The same part will carry out what the choices of written events do.
- Found while building: the shipments of a midnight are only looked at if one stands when the day closes. A shipment that a written order sets right after that would have sailed a day late.
