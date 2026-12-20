# Microcharts TemperatureChart / LightChart

- **Status:** Resolved — `ChartView` bound to `TemperatureChart` emits `RadialGaugeChart`; `LightChart` emits `BarGaugeChart`.
- **Message:** Microcharts ChartView was always mapped to DoughnutChart, so booked Home gauges stayed empty.

## Implemented Smalltalk

```smalltalk
RadialGaugeChart new
    minimum: (model at: #temperatureMinimum);
    maximum: (model at: #temperatureMaximum);
    current: (model at: #temperatureCurrent);
    desired: (model at: #temperatureDesired);
    unit: '°'

BarGaugeChart new
    minimum: (model at: #lightMinimum);
    maximum: (model at: #lightMaximum);
    current: (model at: #lightCurrent);
    unit: '%'
```

## Host / emitter notes

- Fake IoT defaults: temperature 71° current / 76° desired (60–90); ambient light 80% (0–100).
- Hosts scale stroke and captions with chart width (`width / 465`), matching Microcharts `TemperatureChart` / `LightChart`.
- `GreenChart` stays hidden (`IsVisible=False`); Home shows `be_green.png` with `aspectFit` filling the cell.
