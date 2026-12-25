#!/usr/bin/env ruby
# frozen_string_literal: true

require 'fileutils'
require 'xcodeproj'

root_dir = File.expand_path('..', __dir__)
ios_app_root = File.join(root_dir, 'ios', 'App')
project_path = File.join(ios_app_root, 'App.xcodeproj')
app_dir = File.join(ios_app_root, 'App')
widget_dir = File.join(ios_app_root, 'DayNewLiveActivityExtension')

bundle_id = ENV.fetch('APP_BUNDLE_ID', 'com.daynew.ios')
widget_bundle_id = "#{bundle_id}.liveactivity"
app_version = ENV.fetch('APP_VERSION', '1.0.0')
build_number = ENV.fetch('BUILD_NUMBER', '1')

raise "Xcode project not found at #{project_path}" unless File.exist?(project_path)

puts "==> Configuring DayNew iOS native project (#{bundle_id} v#{app_version} (#{build_number}))"

# 1. Copy App Swift sources
%w[
  DayNewActivityAttributes.swift
  DayNewIslandPlugin.swift
  MainViewController.swift
].each do |fname|
  src = File.join(root_dir, 'ios-native', 'App', fname)
  dst = File.join(app_dir, fname)
  FileUtils.cp(src, dst)
end

# 2. Copy Widget Extension files
FileUtils.mkdir_p(widget_dir)
%w[
  DayNewLiveActivityWidget.swift
  Info.plist
].each do |fname|
  src = File.join(root_dir, 'ios-native', 'Widget', fname)
  dst = File.join(widget_dir, fname)
  FileUtils.cp(src, dst)
end

# 3. Copy 1024x1024 opaque AppIcon matching Capacitor 7 Contents.json ("AppIcon-512@2x.png")
icon_src = File.join(root_dir, 'public', 'icons', 'icon-1024.png')
icon_dst = File.join(app_dir, 'Assets.xcassets', 'AppIcon.appiconset', 'AppIcon-512@2x.png')
if File.exist?(icon_src) && Dir.exist?(File.dirname(icon_dst))
  FileUtils.cp(icon_src, icon_dst)
  puts '==> Copied 1024x1024 AppIcon-512@2x.png'
end

# 4. Point Main.storyboard to MainViewController (registers DayNewIslandPlugin)
storyboard_path = File.join(app_dir, 'Base.lproj', 'Main.storyboard')
if File.exist?(storyboard_path)
  sb = File.read(storyboard_path, encoding: 'UTF-8')
  updated_sb = sb.sub(
    'customClass="CAPBridgeViewController" customModule="Capacitor"',
    'customClass="MainViewController" customModule="App" customModuleProvider="target"'
  )
  raise 'Failed to update Main.storyboard to MainViewController' if updated_sb == sb

  File.write(storyboard_path, updated_sb, encoding: 'UTF-8')
  puts '==> Updated Main.storyboard -> MainViewController'
end

# 5. Patch App Info.plist with Live Activities flags + daynew:// URL scheme
info_plist_path = File.join(app_dir, 'Info.plist')
plist = Xcodeproj::Plist.read_from_path(info_plist_path)
plist['CFBundleDisplayName'] = '日新'
plist['NSSupportsLiveActivities'] = true
plist['NSSupportsLiveActivitiesFrequentUpdates'] = true
plist['CFBundleURLTypes'] = [
  {
    'CFBundleTypeRole' => 'Editor',
    'CFBundleURLName' => bundle_id,
    'CFBundleURLSchemes' => ['daynew']
  }
]
Xcodeproj::Plist.write_to_path(plist, info_plist_path)
puts '==> Patched Info.plist with NSSupportsLiveActivities & daynew:// URL scheme'

# 6. Modify Xcode project: add Swift files + DayNewLiveActivityExtension target
project = Xcodeproj::Project.open(project_path)
app_target = project.targets.find { |t| t.name == 'App' }
raise 'Could not find App target in App.xcodeproj' unless app_target

app_group = project.main_group.children.find { |g| g.display_name == 'App' || g.path == 'App' }
raise 'Could not find App group in App.xcodeproj' unless app_group

# Ensure project-level deployment target >= 16.2
project.build_configurations.each do |cfg|
  cfg.build_settings['IPHONEOS_DEPLOYMENT_TARGET'] = '16.2'
end

# Configure App target build settings
app_target.build_configurations.each do |cfg|
  bs = cfg.build_settings
  bs['PRODUCT_BUNDLE_IDENTIFIER'] = bundle_id
  bs['MARKETING_VERSION'] = app_version
  bs['CURRENT_PROJECT_VERSION'] = build_number
  bs['IPHONEOS_DEPLOYMENT_TARGET'] = '16.2'
  bs['SWIFT_VERSION'] = '5.0'
  bs['SWIFT_STRICT_CONCURRENCY'] = 'minimal'
end

# Add Swift source files to App target (idempotent)
app_swift_refs = {}
%w[
  DayNewActivityAttributes.swift
  DayNewIslandPlugin.swift
  MainViewController.swift
].each do |fname|
  existing_ref = app_group.files.find { |f| f.path == fname }
  ref = existing_ref || app_group.new_file(fname)
  app_swift_refs[fname] = ref
  already_added = app_target.source_build_phase.files_references.include?(ref)
  app_target.source_build_phase.add_file_reference(ref) unless already_added
end

# Create or replace DayNewLiveActivityExtension target
existing_ext = project.targets.find { |t| t.name == 'DayNewLiveActivityExtension' }
if existing_ext
  puts '==> Replacing existing DayNewLiveActivityExtension target'
  existing_ext.remove_from_project
end

ext_target = project.new_target(:app_extension, 'DayNewLiveActivityExtension', :ios, '16.2')
ext_target.product_name = 'DayNewLiveActivityExtension'

existing_ext_group = project.main_group.children.find { |g| g.path == 'DayNewLiveActivityExtension' }
existing_ext_group&.remove_from_project
ext_group = project.main_group.new_group('DayNewLiveActivityExtension', 'DayNewLiveActivityExtension')

widget_swift_ref = ext_group.new_file('DayNewLiveActivityWidget.swift')
ext_group.new_file('Info.plist')

# Compile BOTH DayNewLiveActivityWidget.swift and shared DayNewActivityAttributes.swift into the extension
ext_target.source_build_phase.add_file_reference(widget_swift_ref)
ext_target.source_build_phase.add_file_reference(app_swift_refs['DayNewActivityAttributes.swift'])

# Link required Apple frameworks
ext_target.add_system_framework('WidgetKit')
ext_target.add_system_framework('SwiftUI')
ext_target.add_system_framework('ActivityKit')

ext_target.build_configurations.each do |cfg|
  bs = cfg.build_settings
  bs['PRODUCT_BUNDLE_IDENTIFIER'] = widget_bundle_id
  bs['MARKETING_VERSION'] = app_version
  bs['CURRENT_PROJECT_VERSION'] = build_number
  bs['IPHONEOS_DEPLOYMENT_TARGET'] = '16.2'
  bs['INFOPLIST_FILE'] = 'DayNewLiveActivityExtension/Info.plist'
  bs['GENERATE_INFOPLIST_FILE'] = 'NO'
  bs['SWIFT_VERSION'] = '5.0'
  bs['SWIFT_STRICT_CONCURRENCY'] = 'minimal'
  bs['APPLICATION_EXTENSION_API_ONLY'] = 'YES'
  bs['SKIP_INSTALL'] = 'YES'
  bs['CODE_SIGN_STYLE'] = 'Automatic'
  bs['TARGETED_DEVICE_FAMILY'] = '1,2'
  bs['LD_RUNPATH_SEARCH_PATHS'] = [
    '$(inherited)',
    '@executable_path/Frameworks',
    '@executable_path/../../Frameworks'
  ]
end

# Add extension target dependency and Embed Foundation Extensions copy files phase
app_target.add_dependency(ext_target)

embed_phase = app_target.copy_files_build_phases.find { |p| p.name == 'Embed Foundation Extensions' }
embed_phase ||= app_target.new_copy_files_build_phase('Embed Foundation Extensions')
embed_phase.dst_subfolder_spec = '13' # PlugIns
unless embed_phase.files_references.include?(ext_target.product_reference)
  build_file = embed_phase.add_file_reference(ext_target.product_reference, true)
  build_file.settings = { 'ATTRIBUTES' => ['RemoveHeadersOnCopy'] }
end

project.save
puts '==> Successfully configured App + DayNewLiveActivityExtension in App.xcodeproj!'
