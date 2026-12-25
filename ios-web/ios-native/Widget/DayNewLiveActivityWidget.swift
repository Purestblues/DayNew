import ActivityKit
import WidgetKit
import SwiftUI

private func nordColor(for key: String) -> Color {
    switch key {
    case "teal":
        return Color(red: 0.53, green: 0.75, blue: 0.82)
    case "green":
        return Color(red: 0.61, green: 0.76, blue: 0.52)
    case "gold":
        return Color(red: 0.92, green: 0.80, blue: 0.55)
    case "red":
        return Color(red: 0.88, green: 0.48, blue: 0.52)
    default:
        return Color(red: 0.47, green: 0.63, blue: 0.94)
    }
}

private func modeSymbol(for mode: String) -> String {
    switch mode {
    case "focus":
        return "timer"
    case "timeline":
        return "calendar.badge.clock"
    default:
        return "target"
    }
}

private func modeTitle(for mode: String) -> String {
    switch mode {
    case "focus":
        return "专注中"
    case "timeline":
        return "时间轴"
    default:
        return "今日目标"
    }
}

@available(iOS 16.2, *)
struct LiveTimerOrBadgeView: View {
    let state: DayNewActivityAttributes.ContentState
    let accent: Color
    let compact: Bool

    var body: some View {
        if state.timerRunning,
           let start = state.timerStartDate,
           let end = state.timerEndDate,
           end > start {
            Text(timerInterval: start...end, countsDown: state.timerCountsDown)
                .monospacedDigit()
                .font(.system(size: compact ? 12.5 : 22, weight: compact ? .bold : .semibold, design: .rounded))
                .foregroundStyle(accent)
                .frame(maxWidth: compact ? 56 : 112, alignment: .trailing)
                .minimumScaleFactor(0.75)
                .lineLimit(1)
        } else if state.timerRunning, let start = state.timerStartDate {
            Text(start, style: .timer)
                .monospacedDigit()
                .font(.system(size: compact ? 12.5 : 22, weight: compact ? .bold : .semibold, design: .rounded))
                .foregroundStyle(accent)
                .frame(maxWidth: compact ? 56 : 112, alignment: .trailing)
                .minimumScaleFactor(0.75)
                .lineLimit(1)
        } else {
            Text(state.compactBadge.isEmpty ? "\(state.todayDone)/\(state.todayTotal)" : state.compactBadge)
                .monospacedDigit()
                .font(.system(size: compact ? 12 : 19, weight: .bold, design: .rounded))
                .foregroundStyle(accent)
                .lineLimit(1)
                .minimumScaleFactor(0.78)
        }
    }
}

@available(iOS 16.2, *)
struct DayNewLockScreenView: View {
    let state: DayNewActivityAttributes.ContentState

    var body: some View {
        let accent = nordColor(for: state.accentKey)
        VStack(alignment: .leading, spacing: 10) {
            HStack(alignment: .center, spacing: 10) {
                ZStack {
                    Circle()
                        .fill(accent.opacity(0.22))
                        .frame(width: 34, height: 34)
                    Image(systemName: modeSymbol(for: state.mode))
                        .font(.system(size: 15, weight: .semibold))
                        .foregroundStyle(accent)
                }

                VStack(alignment: .leading, spacing: 2) {
                    Text(state.title)
                        .font(.system(size: 15, weight: .semibold))
                        .foregroundStyle(.white)
                        .lineLimit(1)
                    if !state.subtitle.isEmpty {
                        Text(state.subtitle)
                            .font(.system(size: 12))
                            .foregroundStyle(.white.opacity(0.72))
                            .lineLimit(1)
                    }
                }

                Spacer(minLength: 6)

                LiveTimerOrBadgeView(state: state, accent: accent, compact: false)
            }

            ProgressView(value: min(max(state.progress, 0), 1))
                .tint(accent)

            HStack(spacing: 8) {
                Text("今日 \(state.todayDone)/\(state.todayTotal)")
                    .monospacedDigit()
                    .font(.system(size: 11.5, weight: .semibold))
                    .foregroundStyle(.white.opacity(0.86))

                if state.overdueCount > 0 {
                    Text("逾期 \(state.overdueCount)")
                        .monospacedDigit()
                        .font(.system(size: 10.5, weight: .bold))
                        .foregroundStyle(nordColor(for: "red"))
                        .padding(.horizontal, 6)
                        .padding(.vertical, 2)
                        .background(nordColor(for: "red").opacity(0.2), in: Capsule())
                }

                Spacer(minLength: 4)

                if !state.topGoalTitle.isEmpty {
                    Text("\(state.topGoalTitle) · \(state.topGoalPct)%")
                        .font(.system(size: 11))
                        .foregroundStyle(.white.opacity(0.7))
                        .lineLimit(1)
                } else if !state.nextTimelineLabel.isEmpty {
                    Text(state.nextTimelineLabel)
                        .font(.system(size: 11))
                        .foregroundStyle(.white.opacity(0.7))
                        .lineLimit(1)
                }
            }
        }
        .padding(.horizontal, 16)
        .padding(.vertical, 14)
        .activityBackgroundTint(Color(red: 0.08, green: 0.10, blue: 0.15).opacity(0.92))
        .activitySystemActionForegroundColor(.white)
    }
}

@available(iOS 16.2, *)
struct DayNewLiveActivityWidget: Widget {
    var body: some WidgetConfiguration {
        ActivityConfiguration(for: DayNewActivityAttributes.self) { context in
            DayNewLockScreenView(state: context.state)
                .widgetURL(URL(string: "daynew://open"))
        } dynamicIsland: { context in
            let state = context.state
            let accent = nordColor(for: state.accentKey)

            return DynamicIsland {
                DynamicIslandExpandedRegion(.leading) {
                    HStack(spacing: 6) {
                        Image(systemName: modeSymbol(for: state.mode))
                            .font(.system(size: 13, weight: .semibold))
                            .foregroundStyle(accent)
                        Text(modeTitle(for: state.mode))
                            .font(.system(size: 11.5, weight: .bold))
                            .foregroundStyle(accent)
                    }
                    .padding(.leading, 4)
                }

                DynamicIslandExpandedRegion(.trailing) {
                    LiveTimerOrBadgeView(state: state, accent: accent, compact: false)
                        .padding(.trailing, 4)
                }

                DynamicIslandExpandedRegion(.center) {
                    VStack(spacing: 2) {
                        Text(state.title)
                            .font(.system(size: 14.5, weight: .semibold))
                            .foregroundStyle(.white)
                            .lineLimit(1)
                        if !state.subtitle.isEmpty {
                            Text(state.subtitle)
                                .font(.system(size: 11.5))
                                .foregroundStyle(.white.opacity(0.72))
                                .lineLimit(1)
                        }
                    }
                }

                DynamicIslandExpandedRegion(.bottom) {
                    VStack(spacing: 7) {
                        ProgressView(value: min(max(state.progress, 0), 1))
                            .tint(accent)

                        HStack(spacing: 8) {
                            Text(state.nextTimelineLabel)
                                .font(.system(size: 11))
                                .foregroundStyle(.white.opacity(0.78))
                                .lineLimit(1)

                            Spacer(minLength: 4)

                            if state.overdueCount > 0 {
                                Text("逾期\(state.overdueCount)")
                                    .monospacedDigit()
                                    .font(.system(size: 10.5, weight: .bold))
                                    .foregroundStyle(nordColor(for: "red"))
                            }

                            if !state.topGoalTitle.isEmpty {
                                Text("\(state.topGoalTitle) \(state.topGoalPct)%")
                                    .monospacedDigit()
                                    .font(.system(size: 11, weight: .medium))
                                    .foregroundStyle(accent)
                                    .lineLimit(1)
                            } else {
                                Text("今日 \(state.todayDone)/\(state.todayTotal)")
                                    .monospacedDigit()
                                    .font(.system(size: 11, weight: .medium))
                                    .foregroundStyle(.white.opacity(0.8))
                            }
                        }
                    }
                    .padding(.horizontal, 4)
                    .padding(.top, 2)
                }
            } compactLeading: {
                HStack(spacing: 4) {
                    Image(systemName: modeSymbol(for: state.mode))
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundStyle(accent)
                    Circle()
                        .fill(accent)
                        .frame(width: 5, height: 5)
                }
                .padding(.leading, 2)
            } compactTrailing: {
                LiveTimerOrBadgeView(state: state, accent: accent, compact: true)
                    .padding(.trailing, 2)
            } minimal: {
                Image(systemName: modeSymbol(for: state.mode))
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundStyle(accent)
            }
            .widgetURL(URL(string: "daynew://open"))
            .keylineTint(accent)
        }
    }
}

@available(iOS 16.2, *)
@main
struct DayNewLiveActivityBundle: WidgetBundle {
    var body: some Widget {
        DayNewLiveActivityWidget()
    }
}
