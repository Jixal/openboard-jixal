import XCTest
@testable import OpenBoard

final class BackupRetentionTests: XCTestCase {
    @MainActor func testPruneOnlyRemovesOldOpenBoardExports() async throws {
        let manager = FileManager.default
        let folder = manager.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try manager.createDirectory(at: folder, withIntermediateDirectories: true)
        defer { try? manager.removeItem(at: folder) }
        let keep = ["000.json", "OpenBoard notes.json", "OpenBoard 2026-99-99T00-00-00.json", "zzz.json"]
        let backups = (0...Backups.kept).map { Backups.filename(for: Date(timeIntervalSince1970: Double($0))) }
        for name in keep + backups {
            try Data().write(to: folder.appendingPathComponent(name))
        }
        let directory = "OpenBoard 1969-01-01T00-00-00.json"
        try manager.createDirectory(at: folder.appendingPathComponent(directory), withIntermediateDirectories: false)
        Backups.prune(folder)
        let files = try manager.contentsOfDirectory(atPath: folder.path)
        XCTAssertEqual(Set(files), Set(keep + [directory] + Array(backups.dropFirst())))
    }
}
