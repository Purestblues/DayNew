import Foundation
import ActivityKit

@available(iOS 16.2, *)
public struct DayNewActivityAttributes: ActivityAttributes, Sendable {
    public struct ContentState: Codable, Hashable, Sendable {
        public var mode: String
        public var title: String
        public var subtitle: String
        public var accentKey: String
        public var timerStartDate: Date?
        public var timerEndDate: Date?
        public var timerCountsDown: Bool
        public var timerRunning: Bool
        public var progress: Double
        public var compactBadge: String
        public var todayDone: Int
        public var todayTotal: Int
        public var overdueCount: Int
        public var nextTimelineLabel: String
        public var topGoalTitle: String
        public var topGoalPct: Int

        public init(
            mode: String,
            title: String,
            subtitle: String,
            accentKey: String,
            timerStartDate: Date?,
            timerEndDate: Date?,
            timerCountsDown: Bool,
            timerRunning: Bool,
            progress: Double,
            compactBadge: String,
            todayDone: Int,
            todayTotal: Int,
            overdueCount: Int,
            nextTimelineLabel: String,
            topGoalTitle: String,
            topGoalPct: Int
        ) {
            self.mode = mode
            self.title = title
            self.subtitle = subtitle
            self.accentKey = accentKey
            self.timerStartDate = timerStartDate
            self.timerEndDate = timerEndDate
            self.timerCountsDown = timerCountsDown
            self.timerRunning = timerRunning
            self.progress = progress
            self.compactBadge = compactBadge
            self.todayDone = todayDone
            self.todayTotal = todayTotal
            self.overdueCount = overdueCount
            self.nextTimelineLabel = nextTimelineLabel
            self.topGoalTitle = topGoalTitle
            self.topGoalPct = topGoalPct
        }
    }

    public var sessionKey: String

    public init(sessionKey: String) {
        self.sessionKey = sessionKey
    }
}
