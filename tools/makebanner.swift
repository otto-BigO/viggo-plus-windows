import AppKit
import CoreText

// docs/banner.png: ikon + "Viggo+" + undertekst på Viggo-blå baggrund, som Mac-repoets banner.
// Skriften er Inter fra appen. Kør på en Mac: swift tools/makebanner.swift
let root = URL(fileURLWithPath: #filePath).deletingLastPathComponent().deletingLastPathComponent()
let fonts = root.appendingPathComponent("src/ViggoPlus.Windows/Fonts")
for f in ["InterDisplay-Bold.ttf", "Inter-Medium.ttf"] {
    CTFontManagerRegisterFontsForURL(fonts.appendingPathComponent(f) as CFURL, .process, nil)
}

let w = 1600, h = 500
let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: w, pixelsHigh: h, bitsPerSample: 8, samplesPerPixel: 4,
                           hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
NSGraphicsContext.saveGraphicsState()
NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
let r = NSRect(x: 0, y: 0, width: w, height: h)
NSGradient(colors: [NSColor(srgbRed: 0x30/255, green: 0x6A/255, blue: 0xBD/255, alpha: 1),
                    NSColor(srgbRed: 0x1F/255, green: 0x4E/255, blue: 0x96/255, alpha: 1)])!
    .draw(in: NSBezierPath(roundedRect: r, xRadius: 40, yRadius: 40), angle: -90)
if let icon = NSImage(contentsOf: root.appendingPathComponent("docs/icon.png")) {
    icon.draw(in: NSRect(x: 110, y: 70, width: 360, height: 360))
}
let title = NSAttributedString(string: "Viggo+", attributes: [
    .font: NSFont(name: "InterDisplay-Bold", size: 150)!, .foregroundColor: NSColor.white, .kern: -3])
title.draw(at: NSPoint(x: 516, y: 232))
let sub = NSAttributedString(string: "Dit Viggo-skema i proceslinjen på Windows", attributes: [
    .font: NSFont(name: "Inter-Medium", size: 44)!, .foregroundColor: NSColor.white.withAlphaComponent(0.85)])
sub.draw(at: NSPoint(x: 528, y: 150))
NSGraphicsContext.restoreGraphicsState()
try! rep.representation(using: .png, properties: [:])!.write(to: root.appendingPathComponent("docs/banner.png"))
