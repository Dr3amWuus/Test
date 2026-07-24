import SwiftUI

/// Einstellungen (§ Screens › Settings): Audio section + App section.
struct SettingsScreen: View {
    @EnvironmentObject var store: AppStore

    var body: some View {
        VStack(spacing: 0) {
            SubScreenHeader(title: "EINSTELLUNGEN")
            ScrollView {
                VStack(alignment: .leading, spacing: 16) {
                    SectionLabel(text: "◆ AUDIO")
                    VStack(spacing: 0) {
                        Button { store.push(.equalizer) } label: {
                            settingRow(label: "Equalizer", trailing: {
                                HStack(spacing: 6) {
                                    Text(store.eq.preset).font(.vt(15)).foregroundStyle(Palette.lilac)
                                    Text("›").foregroundStyle(Palette.lilac)
                                }
                            })
                        }.buttonStyle(.plain)
                        Divider().overlay(Palette.glassBorder)
                        settingRow(label: "Audio-Qualität", trailing: {
                            HStack(spacing: 6) {
                                ForEach(DemoCatalog.qualityOptions, id: \.self) { qOpt in
                                    Button { store.quality = qOpt } label: {
                                        Chip(label: qOpt == "FLAC" ? "FLAC" : "\(qOpt)", active: store.quality == qOpt)
                                    }.buttonStyle(.plain)
                                }
                            }
                        })
                        Divider().overlay(Palette.glassBorder)
                        toggleRow(label: "Crossfade", isOn: $store.crossfade)
                        Divider().overlay(Palette.glassBorder)
                        toggleRow(label: "Gapless-Wiedergabe", isOn: $store.gapless)
                    }
                    .glass()

                    SectionLabel(text: "◆ APP")
                    HStack {
                        Text("Version").font(.px(15)).foregroundStyle(Palette.textBody)
                        Spacer()
                        Text("0.1.0 (Demo)").font(.vt(15)).foregroundStyle(Palette.textMuted)
                    }.padding(14).glass()
                }
                .padding(.horizontal, 14).padding(.top, 12)
            }
        }
    }

    private func settingRow<T: View>(label: String, @ViewBuilder trailing: () -> T) -> some View {
        HStack {
            Text(label).font(.px(15)).foregroundStyle(Palette.textBody)
            Spacer()
            trailing()
        }.padding(14)
    }

    private func toggleRow(label: String, isOn: Binding<Bool>) -> some View {
        HStack {
            Text(label).font(.px(15)).foregroundStyle(Palette.textBody)
            Spacer()
            Toggle("", isOn: isOn).labelsHidden().tint(Palette.primary)
        }.padding(14)
    }
}
