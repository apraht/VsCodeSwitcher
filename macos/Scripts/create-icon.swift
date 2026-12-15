import AppKit
let directory = URL(fileURLWithPath: CommandLine.arguments[1])
try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
for size in [16, 32, 128, 256, 512] {
    for scale in [1, 2] {
        let pixels = size * scale
        let bitmap = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: pixels, pixelsHigh: pixels, bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: bitmap)
        let side = CGFloat(pixels)
        let rect = NSRect(x: side * 0.08, y: side * 0.08, width: side * 0.84, height: side * 0.84)
        let path = NSBezierPath(roundedRect: rect, xRadius: side * 0.19, yRadius: side * 0.19)
        NSGradient(starting: NSColor(srgbRed: 0.20, green: 0.52, blue: 0.98, alpha: 1), ending: NSColor(srgbRed: 0.10, green: 0.23, blue: 0.64, alpha: 1))!.draw(in: path, angle: -90)
        NSColor.white.withAlphaComponent(0.7).setStroke()
        let back = NSBezierPath(roundedRect: NSRect(x: side * 0.30, y: side * 0.39, width: side * 0.45, height: side * 0.34), xRadius: side * 0.04, yRadius: side * 0.04)
        back.lineWidth = max(1, side * 0.035); back.stroke()
        NSColor.white.setStroke()
        let front = NSBezierPath(roundedRect: NSRect(x: side * 0.23, y: side * 0.27, width: side * 0.45, height: side * 0.34), xRadius: side * 0.04, yRadius: side * 0.04)
        front.lineWidth = max(1, side * 0.035); front.stroke()
        NSGraphicsContext.restoreGraphicsState()
        let name = "icon_\(size)x\(size)\(scale == 2 ? "@2x" : "").png"
        try bitmap.representation(using: .png, properties: [:])!.write(to: directory.appendingPathComponent(name))
    }
}
