import Foundation
import Capacitor
import ActivityKit

@objc(DayNewIslandPlugin)
public class DayNewIslandPlugin: CAPPlugin, CAPBridgedPlugin {
    public let identifier = "DayNewIslandPlugin"
    public let jsName = "DayNewIsland"
    public let pluginMethods: [CAPPluginMethod] = [
        CAPPluginMethod(name: "isSupported", returnType: CAPPluginReturnPromise),
        CAPPluginMethod(name: "syncActivity", returnType: CAPPluginReturnPromise),
        CAPPluginMethod(name: "endActivity", returnType: CAPPluginReturnPromise)
    ]

    @objc func isSupported(_ call: CAPPluginCall) {
        if #available(iOS 16.2, *) {
            let info = ActivityAuthorizationInfo()
            call.resolve([
                "supported": true,
                "enabled": info.areActivitiesEnabled
            ])
        } else {
            call.resolve([
                "supported": false,
                "enabled": false
            ])
        }
    }

    @objc func syncActivity(_ call: CAPPluginCall) {
        guard #available(iOS 16.2, *) else {
            call.resolve(["active": false])
            return
        }

        guard ActivityAuthorizationInfo().areActivitiesEnabled else {
            call.resolve(["active": false])
            return
        }

        // Extract all fields synchronously BEFORE entering async Task (Swift concurrency safe).
        let mode = call.getString("mode") ?? "goals"
        let title = call.getString("title") ?? "日新"
        let subtitle = call.getString("subtitle") ?? ""
        let accentKey = call.getString("accentKey") ?? "blue"
        let startSec = call.getDouble("timerStartEpochSec")
        let endSec = call.getDouble("timerEndEpochSec")
        let timerCountsDown = call.getBool("timerCountsDown") ?? false
        let timerRunning = call.getBool("timerRunning") ?? false
        let progress = max(0.0, min(1.0, call.getDouble("progress") ?? 0.0))
        let compactBadge = call.getString("compactBadge") ?? ""
        let todayDone = call.getInt("todayDone") ?? 0
        let todayTotal = call.getInt("todayTotal") ?? 0
        let overdueCount = call.getInt("overdueCount") ?? 0
        let nextTimelineLabel = call.getString("nextTimelineLabel") ?? ""
        let topGoalTitle = call.getString("topGoalTitle") ?? ""
        let topGoalPct = call.getInt("topGoalPct") ?? 0

        let timerStartDate = startSec.map { Date(timeIntervalSince1970: $0) }
        let timerEndDate = endSec.map { Date(timeIntervalSince1970: $0) }

        let state = DayNewActivityAttributes.ContentState(
            mode: mode,
            title: title,
            subtitle: subtitle,
            accentKey: accentKey,
            timerStartDate: timerStartDate,
            timerEndDate: timerEndDate,
            timerCountsDown: timerCountsDown,
            timerRunning: timerRunning,
            progress: progress,
            compactBadge: compactBadge,
            todayDone: todayDone,
            todayTotal: todayTotal,
            overdueCount: overdueCount,
            nextTimelineLabel: nextTimelineLabel,
            topGoalTitle: topGoalTitle,
            topGoalPct: topGoalPct
        )

        let staleDate: Date? = {
            if let end = timerEndDate, end > Date() {
                return end.addingTimeInterval(300)
            }
            return Date().addingTimeInterval(1800)
        }()

        Task {
            let content = ActivityContent(state: state, staleDate: staleDate)
            if let existing = Activity<DayNewActivityAttributes>.activities.first {
                await existing.update(content)
                call.resolve(["active": true, "id": existing.id])
            } else {
                do {
                    let attributes = DayNewActivityAttributes(sessionKey: "daynew-live")
                    let activity = try Activity.request(
                        attributes: attributes,
                        content: content,
                        pushType: nil
                    )
                    call.resolve(["active": true, "id": activity.id])
                } catch {
                    call.resolve(["active": false, "error": error.localizedDescription])
                }
            }
        }
    }

    @objc func endActivity(_ call: CAPPluginCall) {
        guard #available(iOS 16.2, *) else {
            call.resolve(["ended": false])
            return
        }

        Task {
            for activity in Activity<DayNewActivityAttributes>.activities {
                await activity.end(nil, dismissalPolicy: .immediate)
            }
            call.resolve(["ended": true])
        }
    }
}
