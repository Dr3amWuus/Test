import SwiftUI

/// Quellen (§ Screens › Sources): Jellyfin server card, local storage card,
/// library-health card. The Jellyfin connect flow is still the fake 1.2s success.
struct SourcesScreen: View {
    @EnvironmentObject var store: AppStore
    @State private var showConnect = false

    var body: some View {
        VStack(spacing: 0) {
            SubScreenHeader(title: "QUELLEN")
            ScrollView {
                VStack(alignment: .leading, spacing: 14) {
                    jellyfinCard
                    localCard
                    healthCard
                    Color.clear.frame(height: 12)
                }
                .padding(.horizontal, 14).padding(.top, 12)
            }
        }
        .sheet(isPresented: $showConnect) { connectSheet }
    }

    private var jellyfinCard: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                Text("Wohnzimmer-Server").font(.px(16)).fontWeight(.semibold).foregroundStyle(.white)
                Spacer()
                Text("HAUPT-ANBIETER").font(.ps(7)).foregroundStyle(Palette.teal)
                    .padding(.horizontal, 7).padding(.vertical, 4)
                    .background(Capsule().stroke(Palette.teal.opacity(0.5)))
            }
            HStack(spacing: 7) {
                PulsingDot()
                Text(store.jfURL).font(.vt(15)).foregroundStyle(Palette.textMuted)
            }
            HStack(spacing: 8) {
                statChip("8.412", "Songs"); statChip("642", "Alben"); statChip("FLAC", "Qualität")
            }
            HStack(spacing: 10) {
                Button {} label: {
                    Text("BIBLIOTHEK SCANNEN").font(.ps(8)).foregroundStyle(.white)
                        .padding(.horizontal, 12).padding(.vertical, 10).background(AccentPill())
                }.buttonStyle(.plain)
                Button { showConnect = true } label: {
                    Text("⚙").font(.system(size: 16)).foregroundStyle(.white)
                        .frame(width: 40, height: 38).glass(cornerRadius: 10)
                }.buttonStyle(.plain)
            }
            Text("Zuletzt synchronisiert: vor 12 Min").font(.vt(13)).foregroundStyle(Palette.textMuted)
        }
        .padding(14).frame(maxWidth: .infinity, alignment: .leading).glass()
    }

    private var localCard: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                Text("📱 Dieses Gerät").font(.px(16)).fontWeight(.semibold).foregroundStyle(.white)
                Spacer()
                SourceTag(source: .local)
            }
            Text("18,2 GB von 64 GB belegt").font(.vt(15)).foregroundStyle(Palette.textMuted)
            ProgressView(value: 18.2, total: 64).tint(Palette.amber)
        }
        .padding(14).frame(maxWidth: .infinity, alignment: .leading).glass()
    }

    private var healthCard: some View {
        VStack(alignment: .leading, spacing: 10) {
            SectionLabel(text: "◆ BIBLIOTHEKS-GESUNDHEIT")
            HStack(spacing: 8) {
                statChip("\(store.health.dupes)", "Duplikate")
                statChip("\(store.health.missingMeta)", "Fehlende Tags")
                statChip("\(store.health.lowBitrate)", "Niedrige Bitrate")
            }
            Button { store.startHealthScan() } label: {
                Text(store.health.scanning ? "SCANNE…" : "SCAN STARTEN")
                    .font(.ps(9)).foregroundStyle(.white)
                    .frame(maxWidth: .infinity).padding(.vertical, 12).background(AccentPill())
            }.buttonStyle(.plain).disabled(store.health.scanning)
            Text(store.health.status).font(.vt(13)).foregroundStyle(Palette.textMuted)
        }
        .padding(14).frame(maxWidth: .infinity, alignment: .leading).glass()
    }

    private func statChip(_ value: String, _ label: String) -> some View {
        VStack(spacing: 3) {
            Text(value).font(.ps(11)).foregroundStyle(.white)
            Text(label).font(.vt(12)).foregroundStyle(Palette.textMuted)
        }
        .frame(maxWidth: .infinity).padding(.vertical, 10)
        .background(RoundedRectangle(cornerRadius: 10).fill(Palette.glassFill))
    }

    private var connectSheet: some View {
        VStack(spacing: 14) {
            Capsule().fill(.white.opacity(0.2)).frame(width: 40, height: 4).padding(.top, 8)
            Text("JELLYFIN VERBINDEN").font(.ps(11)).foregroundStyle(.white)
            TextField("Server-URL", text: $store.jfURL).textFieldStyle(.plain)
                .font(.vt(17)).foregroundStyle(.white).padding(12).glass(cornerRadius: 10)
            TextField("Benutzername", text: $store.jfUser)
                .font(.vt(17)).foregroundStyle(.white).padding(12).glass(cornerRadius: 10)
            SecureField("Passwort", text: $store.jfPass)
                .font(.vt(17)).foregroundStyle(.white).padding(12).glass(cornerRadius: 10)
            Button { store.connectJellyfin() } label: {
                Text(store.jfConnecting ? "Verbinde…" : "Verbinden")
                    .font(.ps(10)).foregroundStyle(.white)
                    .frame(maxWidth: .infinity).padding(.vertical, 13).background(AccentPill())
            }.buttonStyle(.plain).disabled(store.jfConnecting)
            Text("Demo: verbindet immer nach 1,2 s. Echte Jellyfin-Auth folgt.")
                .font(.vt(12)).foregroundStyle(Palette.textMuted).multilineTextAlignment(.center)
            Spacer()
        }
        .padding(20).background(AppBackground())
        .onChange(of: store.jfConnecting) { c in if !c && store.jfConnected { showConnect = false } }
        .presentationDetents([.medium])
    }
}
