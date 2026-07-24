import SwiftUI

/// Back button + pixel title, used by nested screens (§ back stack).
struct SubScreenHeader: View {
    @EnvironmentObject var store: AppStore
    let title: String
    var body: some View {
        HStack(spacing: 12) {
            Button { store.back() } label: {
                Text("‹").font(.ps(16)).foregroundStyle(.white)
                    .frame(width: 40, height: 40).glass(cornerRadius: 10)
            }.buttonStyle(.plain)
            Text(title).font(.ps(15)).foregroundStyle(.white)
            Spacer()
        }
        .padding(.horizontal, 14).padding(.top, 10)
    }
}
