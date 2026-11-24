'From Pharo12.0 of 15 March 2026 [Build #1200] on 22 November 2026'!
Object subclass: #PharoRectangle
    instanceVariableNames: 'width height'
    classVariableNames: ''
    package: 'Geometry-Domain'!

!PharoRectangle methodsFor: 'accessing'!
width: w height: h
    width := w.
    height := h! !

!PharoRectangle methodsFor: 'geometry'!
area
    ^ width * height!

perimeter
    ^ 2 * (width + height)! !
