import { addDays, todayLocalDateStr } from './dateUtils';
import { HlcClock, stampFields } from './hlc';
import { endOfWeek, nextMonday } from './laneRules';
import { REMIND_DEFAULT } from './remindRules';
import { REPEAT_DAILY, REPEAT_WEEKLY } from './repeatRules';
import { GOAL_FIELDS, LOCATION_FIELDS, PERSON_FIELDS, PRESET_FIELDS, SCHEDULE_FIELDS, TAG_FIELDS } from './syncMergeEngine';
import type { GoalDto, LocationDto, PersonDto, PresetDto, ScheduleDto, StoreDto, TagDto } from './types';

/**
 * Generates a curated, visually rich Chinese demo dataset covering all DayNew features:
 * - 5 lanes (overdue / today / tomorrow / this week / later)
 * - Today timed blocks for timeline view
 * - Goals with subgoal trees and graph edges
 * - Tags, Persons, Locations
 * - Deadline-only tasks (with HH:mm)
 * - Future (undated) tasks
 * - Quick schedule presets
 */
export function seedDemoStore(clock: HlcClock, todayStr: string = todayLocalDateStr()): StoreDto {
  const mkGoal = (g: Omit<GoalDto, 'hlc' | 'del' | 'fieldHlcs'>): GoalDto => {
    const hlc = clock.tick();
    return { ...g, hlc, del: false, fieldHlcs: stampFields(hlc, GOAL_FIELDS) };
  };
  const mkTag = (id: string, name: string, color: string): TagDto => {
    const hlc = clock.tick();
    return { id, name, color, hlc, del: false, fieldHlcs: stampFields(hlc, TAG_FIELDS) };
  };
  const mkPerson = (id: string, name: string): PersonDto => {
    const hlc = clock.tick();
    return { id, name, hlc, del: false, fieldHlcs: stampFields(hlc, PERSON_FIELDS) };
  };
  const mkLocation = (id: string, name: string): LocationDto => {
    const hlc = clock.tick();
    return { id, name, hlc, del: false, fieldHlcs: stampFields(hlc, LOCATION_FIELDS) };
  };
  const mkPreset = (p: Omit<PresetDto, 'hlc' | 'del' | 'fieldHlcs'>): PresetDto => {
    const hlc = clock.tick();
    return { ...p, hlc, del: false, fieldHlcs: stampFields(hlc, PRESET_FIELDS) };
  };
  const mkSchedule = (s: Omit<ScheduleDto, 'hlc' | 'del' | 'fieldHlcs'>): ScheduleDto => {
    const hlc = clock.tick();
    return { ...s, hlc, del: false, fieldHlcs: stampFields(hlc, SCHEDULE_FIELDS) };
  };

  const tomorrow = addDays(todayStr, 1);
  const inTwoDays = addDays(todayStr, 2);
  const thisWeek = endOfWeek(todayStr);
  const nextWeek = nextMonday(todayStr);
  const yesterday = addDays(todayStr, -1);

  const goalIos = mkGoal({
    id: 'goal_ios01',
    title: '日新 iOS 端体验打磨',
    color: '#527CE6',
    isCompleted: false,
    due: addDays(todayStr, 21),
    rootX: 40,
    rootY: 160,
    nodes: [
      { id: 'n_ui', title: '液态玻璃视觉规范', isCompleted: true, due: addDays(todayStr, 2), x: 300, y: 60 },
      { id: 'n_gesture', title: '拖拽与滑动手势调优', isCompleted: false, due: addDays(todayStr, 7), x: 300, y: 165 },
      { id: 'n_sync', title: 'WebDAV 跨端同步联调', isCompleted: false, due: addDays(todayStr, 14), x: 300, y: 270 },
      { id: 'n_release', title: '真机测试与主屏图标', isCompleted: false, due: addDays(todayStr, 21), x: 560, y: 165 },
    ],
    edges: [
      { fromId: '__root__', toId: 'n_ui', kind: 'belong', label: '视觉', fromSide: 'right', toSide: 'left' },
      { fromId: '__root__', toId: 'n_gesture', kind: 'belong', label: '交互', fromSide: 'right', toSide: 'left' },
      { fromId: '__root__', toId: 'n_sync', kind: 'belong', label: '数据', fromSide: 'right', toSide: 'left' },
      { fromId: 'n_ui', toId: 'n_release', kind: 'sequence', label: null, fromSide: 'right', toSide: 'left' },
      { fromId: 'n_gesture', toId: 'n_release', kind: 'sequence', label: null, fromSide: 'right', toSide: 'left' },
      { fromId: 'n_sync', toId: 'n_release', kind: 'sequence', label: null, fromSide: 'right', toSide: 'left' },
    ],
  });

  const goalLife = mkGoal({
    id: 'goal_life01',
    title: '冬季阅读与体能计划',
    color: '#5C9A64',
    isCompleted: false,
    due: addDays(todayStr, 35),
    rootX: 40,
    rootY: 130,
    nodes: [
      { id: 'n_run', title: '每周三次 5km 慢跑', isCompleted: false, due: null, x: 300, y: 70 },
      { id: 'n_book', title: '精读《设计心理学》', isCompleted: false, due: addDays(todayStr, 18), x: 300, y: 190 },
    ],
    edges: [
      { fromId: '__root__', toId: 'n_run', kind: 'belong', label: '运动', fromSide: 'right', toSide: 'left' },
      { fromId: '__root__', toId: 'n_book', kind: 'belong', label: '阅读', fromSide: 'right', toSide: 'left' },
    ],
  });

  const tagWork = mkTag('tag_work', '设计', '#527CE6');
  const tagDev = mkTag('tag_dev', '研发', '#7B6CF6');
  const tagLife = mkTag('tag_life', '生活', '#5C9A64');
  const tagRead = mkTag('tag_read', '阅读', '#C98A3E');

  const personLin = mkPerson('per_lin', '林微');
  const personZhou = mkPerson('per_zhou', '周远');

  const locStudio = mkLocation('loc_studio', '工作室');
  const locCafe = mkLocation('loc_cafe', '静谧咖啡');
  const locHome = mkLocation('loc_home', '书房');

  const presets: PresetDto[] = [
    mkPreset({
      id: 'pre_focus45',
      title: '深度专注',
      durationMinutes: 45,
      remind: 'pre5,start',
      note: '开启勿扰模式，专心推进核心事项',
      urgent: false,
      important: true,
      goalId: goalIos.id,
      goalRefs: [{ goalId: goalIos.id, nodeId: null }],
      tagIds: [tagDev.id],
      personIds: [],
      locationIds: [locStudio.id],
    }),
    mkPreset({
      id: 'pre_read30',
      title: '沉浸阅读',
      durationMinutes: 30,
      remind: 'start',
      note: '记录 3 条启发笔记',
      urgent: false,
      important: true,
      goalId: goalLife.id,
      goalRefs: [{ goalId: goalLife.id, nodeId: 'n_book' }],
      tagIds: [tagRead.id],
      personIds: [],
      locationIds: [locHome.id],
    }),
    mkPreset({
      id: 'pre_review15',
      title: '日末复盘',
      durationMinutes: 15,
      remind: 'pre5',
      note: '整理未完成事项与明日三大重点',
      urgent: false,
      important: false,
      goalId: null,
      goalRefs: [],
      tagIds: [tagLife.id],
      personIds: [],
      locationIds: [locHome.id],
    }),
    mkPreset({
      id: 'pre_sport45',
      title: '慢跑拉伸',
      durationMinutes: 45,
      remind: 'pre15,start',
      note: '保持轻松配速，跑后拉伸 10 分钟',
      urgent: false,
      important: true,
      goalId: goalLife.id,
      goalRefs: [{ goalId: goalLife.id, nodeId: 'n_run' }],
      tagIds: [tagLife.id],
      personIds: [],
      locationIds: [],
    }),
  ];

  const schedules: ScheduleDto[] = [
    // Overdue
    mkSchedule({
      id: 'sch_over01',
      title: '复核多端同步合并边界用例',
      note: '向右滑可直接标记完成，或长按拖到顶部「今天」快速顺延',
      due: yesterday,
      start: null,
      end: null,
      repeat: '',
      remind: 'end',
      done: false,
      failed: false,
      urgent: true,
      important: true,
      goalId: goalIos.id,
      goalRefs: [{ goalId: goalIos.id, nodeId: 'n_sync' }],
      tagIds: [tagDev.id],
      personIds: [personZhou.id],
      locationIds: [locStudio.id],
      order: 1024,
    }),

    // Today timed & untimed
    mkSchedule({
      id: 'sch_today_01',
      title: '晨间计划与邮箱清空',
      note: '确认今天三件最重要的事',
      due: todayStr,
      start: '09:00',
      end: '09:45',
      repeat: REPEAT_DAILY,
      remind: 'start',
      done: true,
      failed: false,
      urgent: false,
      important: true,
      goalId: null,
      goalRefs: [],
      tagIds: [tagLife.id],
      personIds: [],
      locationIds: [locHome.id],
      order: 512,
    }),
    mkSchedule({
      id: 'sch_today_02',
      title: '精修 Nord Frost 液态玻璃质感',
      note: '核对浅色雪暴与深色极夜两套玻璃描边与高光对比度，确保灵动岛安全区舒适',
      due: todayStr,
      start: '10:15',
      end: '12:00',
      repeat: '',
      remind: REMIND_DEFAULT,
      done: false,
      failed: false,
      urgent: true,
      important: true,
      goalId: goalIos.id,
      goalRefs: [{ goalId: goalIos.id, nodeId: 'n_ui' }],
      tagIds: [tagWork.id],
      personIds: [personLin.id],
      locationIds: [locStudio.id],
      order: 1024,
    }),
    mkSchedule({
      id: 'sch_today_03',
      title: '与林微同步时间轴拖拽手势',
      note: '测试按住空白新建时间块与底边拖动缩放时长体验',
      due: todayStr,
      start: '14:30',
      end: '15:45',
      repeat: '',
      remind: 'pre15,start',
      done: false,
      failed: false,
      urgent: false,
      important: true,
      goalId: goalIos.id,
      goalRefs: [{ goalId: goalIos.id, nodeId: 'n_gesture' }],
      tagIds: [tagWork.id, tagDev.id],
      personIds: [personLin.id],
      locationIds: [locCafe.id],
      order: 2048,
    }),
    mkSchedule({
      id: 'sch_today_04',
      title: '晚间慢跑 5 公里与拉伸',
      note: '完成会自动推进到下一天',
      due: todayStr,
      start: '19:30',
      end: '20:15',
      repeat: REPEAT_DAILY,
      remind: 'pre15',
      done: false,
      failed: false,
      urgent: false,
      important: true,
      goalId: goalLife.id,
      goalRefs: [{ goalId: goalLife.id, nodeId: 'n_run' }],
      tagIds: [tagLife.id],
      personIds: [],
      locationIds: [],
      order: 3072,
    }),
    mkSchedule({
      id: 'sch_today_05',
      title: '提交设计评审截图与交互说明',
      note: '截止时间前上传至共享目录',
      due: `${todayStr} 21:30`,
      start: null,
      end: null,
      repeat: '',
      remind: 'end',
      done: false,
      failed: false,
      urgent: true,
      important: false,
      goalId: goalIos.id,
      goalRefs: [{ goalId: goalIos.id, nodeId: 'n_ui' }],
      tagIds: [tagWork.id],
      personIds: [personZhou.id],
      locationIds: [],
      order: 4096,
    }),

    // Tomorrow
    mkSchedule({
      id: 'sch_tomo_01',
      title: '验证坚果云 WebDAV 局域网同步',
      note: '使用设置页中的「测试连接」验证两端互通',
      due: tomorrow,
      start: '10:00',
      end: '11:30',
      repeat: '',
      remind: 'pre15,start',
      done: false,
      failed: false,
      urgent: false,
      important: true,
      goalId: goalIos.id,
      goalRefs: [{ goalId: goalIos.id, nodeId: 'n_sync' }],
      tagIds: [tagDev.id],
      personIds: [personZhou.id],
      locationIds: [locStudio.id],
      order: 1024,
    }),
    mkSchedule({
      id: 'sch_tomo_02',
      title: '采购手冲咖啡豆与燕麦奶',
      note: '',
      due: tomorrow,
      start: null,
      end: null,
      repeat: '',
      remind: '',
      done: false,
      failed: false,
      urgent: false,
      important: false,
      goalId: null,
      goalRefs: [],
      tagIds: [tagLife.id],
      personIds: [],
      locationIds: [],
      order: 2048,
    }),

    // This week
    mkSchedule({
      id: 'sch_week_01',
      title: '阅读《设计心理学》第三章',
      note: '重点关注示能与意符在触控界面里的运用',
      due: inTwoDays !== tomorrow ? inTwoDays : thisWeek,
      start: null,
      end: null,
      repeat: '',
      remind: '',
      done: false,
      failed: false,
      urgent: false,
      important: true,
      goalId: goalLife.id,
      goalRefs: [{ goalId: goalLife.id, nodeId: 'n_book' }],
      tagIds: [tagRead.id],
      personIds: [],
      locationIds: [locHome.id],
      order: 1024,
    }),
    mkSchedule({
      id: 'sch_week_02',
      title: '本周备份归档与整理桌面',
      note: '导出一份 .daynew.zip v2 备份留存',
      due: thisWeek,
      start: null,
      end: null,
      repeat: REPEAT_WEEKLY,
      remind: 'pre1d,end',
      done: false,
      failed: false,
      urgent: false,
      important: false,
      goalId: null,
      goalRefs: [],
      tagIds: [tagLife.id],
      personIds: [],
      locationIds: [locHome.id],
      order: 2048,
    }),

    // Later
    mkSchedule({
      id: 'sch_later_01',
      title: '整理 v2.0 跨端迭代路线图',
      note: '评估 Capacitor 封装原生小组件与 Live Activity',
      due: `${nextWeek} 18:00`,
      start: null,
      end: null,
      repeat: '',
      remind: 'pre1d',
      done: false,
      failed: false,
      urgent: false,
      important: true,
      goalId: goalIos.id,
      goalRefs: [{ goalId: goalIos.id, nodeId: 'n_release' }],
      tagIds: [tagWork.id, tagDev.id],
      personIds: [personLin.id, personZhou.id],
      locationIds: [locStudio.id],
      order: 1024,
    }),

    // Future (undated)
    mkSchedule({
      id: 'sch_fut_01',
      title: '调研北欧极简白噪音混音素材',
      note: '为专注模式加入可选雪夜壁炉与海浪声',
      due: null,
      start: null,
      end: null,
      repeat: '',
      remind: '',
      done: false,
      failed: false,
      urgent: false,
      important: false,
      goalId: goalIos.id,
      goalRefs: [],
      tagIds: [tagWork.id],
      personIds: [],
      locationIds: [],
      order: 1024,
    }),
    mkSchedule({
      id: 'sch_fut_02',
      title: '周末去美术馆看光影装置展',
      note: '',
      due: null,
      start: null,
      end: null,
      repeat: '',
      remind: '',
      done: false,
      failed: false,
      urgent: false,
      important: false,
      goalId: null,
      goalRefs: [],
      tagIds: [tagLife.id],
      personIds: [personLin.id],
      locationIds: [],
      order: 2048,
    }),
    mkSchedule({
      id: 'sch_fut_03',
      title: '整理今年读过的设计与工具书清单',
      note: '',
      due: null,
      start: null,
      end: null,
      repeat: '',
      remind: '',
      done: false,
      failed: false,
      urgent: false,
      important: false,
      goalId: goalLife.id,
      goalRefs: [],
      tagIds: [tagRead.id],
      personIds: [],
      locationIds: [locHome.id],
      order: 3072,
    }),
  ];

  return {
    version: 1,
    goals: [goalIos, goalLife],
    tags: [tagWork, tagDev, tagLife, tagRead],
    persons: [personLin, personZhou],
    locations: [locStudio, locCafe, locHome],
    schedules,
    presets,
  };
}
