//
//  AppLanguage.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import Foundation
import Observation

enum AppLanguage: String, CaseIterable {
    case korean = "ko", english = "en"
    var locale: Locale { Locale(identifier: rawValue) }
}

/// UI mutates language on the main actor; reading a preference never changes clinical data.
@MainActor @Observable final class AppLanguageSettings {
    static let shared = AppLanguageSettings()
    private(set) var language: AppLanguage
    @ObservationIgnored private let defaults: UserDefaults
    static let preferenceKey = "supervision.app-language"
    init(defaults: UserDefaults = .standard) {
        self.defaults = defaults
        language = defaults.string(forKey: Self.preferenceKey).flatMap(AppLanguage.init(rawValue:)) ?? .korean
    }
    @MainActor func select(_ language: AppLanguage) {
        self.language = language
        defaults.set(language.rawValue, forKey: Self.preferenceKey)
    }
}

/// String interpolation preserves values instead of translating patient names or user input.
struct AppText: ExpressibleByStringLiteral, ExpressibleByStringInterpolation {
    var key: String
    var arguments: [String]
    init(stringLiteral value: String) { key = value; arguments = [] }
    init(stringInterpolation value: StringInterpolation) { key = value.key; arguments = value.arguments }
    struct StringInterpolation: StringInterpolationProtocol {
        var key = ""
        var arguments: [String] = []
        init(literalCapacity: Int, interpolationCount: Int) { key.reserveCapacity(literalCapacity) }
        mutating func appendLiteral(_ value: String) { key += value }
        mutating func appendInterpolation<T>(_ value: T) { key += "%@"; arguments.append(String(describing: value)) }
    }
}

private enum LanguageCatalog {
    static func load(_ code: String) -> [String: String] {
        let root = ProcessInfo.processInfo.environment["SV_LOCALIZATION_RESOURCES"].map { URL(fileURLWithPath: $0) }
            ?? Bundle.main.resourceURL
        guard let url = root?.appendingPathComponent("\(code).lproj/App.strings"),
              let data = try? Data(contentsOf: url),
              let values = try? PropertyListSerialization.propertyList(from: data, format: nil) as? [String: String] else { return [:] }
        return values
    }
    static let english = load("en")
    static let korean = load("ko")
    static let formatTokens = try! NSRegularExpression(pattern: "%@|%[-+0-9.]*[df]")
    static let templates: [(String, NSRegularExpression, String)] = english.keys.sorted { $0.count > $1.count }.compactMap { key in
        let matches = formatTokens.matches(in: key, range: NSRange(key.startIndex..., in: key))
        guard !matches.isEmpty else { return nil }
        var pattern = "", cursor = key.startIndex
        for token in matches {
            guard let range = Range(token.range, in: key) else { continue }
            pattern += NSRegularExpression.escapedPattern(for: String(key[cursor..<range.lowerBound])) + "(.*?)"
            cursor = range.upperBound
        }
        pattern += NSRegularExpression.escapedPattern(for: String(key[cursor...]))
        guard let regex = try? NSRegularExpression(pattern: "^" + pattern + "$", options: [.dotMatchesLineSeparators]) else { return nil }
        let translation = english[key] ?? key
        let englishTemplate = formatTokens.stringByReplacingMatches(in: translation, range: NSRange(translation.startIndex..., in: translation), withTemplate: "%@")
        return (key, regex, englishTemplate)
    }
    static func interpolate(_ template: String, _ arguments: [String]) -> String {
        let parts = template.components(separatedBy: "%@")
        guard parts.count == arguments.count + 1 else { return template }
        return arguments.enumerated().reduce(parts[0]) { $0 + $1.element + parts[$1.offset + 1] }
    }
}

@MainActor func L(_ text: AppText) -> String {
    let values = AppLanguageSettings.shared.language == .english ? LanguageCatalog.english : LanguageCatalog.korean
    let template = values[text.key] ?? text.key
    return LanguageCatalog.interpolate(template, text.arguments)
}

/// Translate app-generated stored statuses without rewriting persisted enum raw values.
/// Do not apply this to free-form patient names, clinical notes or comments.
@MainActor func T(_ value: String) -> String {
    guard AppLanguageSettings.shared.language == .english else { return LanguageCatalog.korean[value] ?? value }
    if let translated = LanguageCatalog.english[value] { return translated }
    for (key, regex, template) in LanguageCatalog.templates {
        guard let match = regex.firstMatch(in: value, range: NSRange(value.startIndex..., in: value)) else { continue }
        var arguments = (1..<match.numberOfRanges).map { index in
            Range(match.range(at: index), in: value).map { String(value[$0]) } ?? ""
        }
        // These slots contain app-owned status/enum labels, rather than patient/user text.
        let semanticSlots: [String: [Int]] = [
            "피드백 · %@": [0], "측정 기록 저장 · %@": [0],
            "%@ 지지 · 벤치 접촉 %@/%@ · %@": [0, 3]
        ]
        for index in semanticSlots[key] ?? [] { arguments[index] = LanguageCatalog.english[arguments[index]] ?? arguments[index] }
        return LanguageCatalog.interpolate(template, arguments)
    }
    return value
}
