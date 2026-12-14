import SwiftUI

@main
struct UniGateApp: App {
    var body: some Scene {
        WindowGroup { Dashboard() }
    }
}

@MainActor
final class Manager: ObservableObject {
    @Published var accounts: [String: Gateway] = [:]
    @Published var quotas: [String: Double] = [:]
    @Published var active: String?
    @Published var manual = false
    @Published var operation: String?
    @Published var message = "Accounts stay in memory until you quit"

    func run(_ title: String, _ action: @escaping @MainActor () async throws -> Void) {
        guard operation == nil else { return }
        operation = title
        Task {
            defer { operation = nil }
            do {
                try await action()
            } catch {
                message = error.localizedDescription
            }
        }
    }

    func refresh(_ user: String) async {
        quotas[user] = try? await accounts[user]?.quota()
    }

    func disconnect() async throws {
        guard let user = active else { return }
        active = nil
        do {
            try await accounts[user]?.authenticate(login: false)
            message = "Disconnected"
        } catch {
            throw GatewayError.logout
        }
    }

    func connect(_ user: String, manual: Bool) async throws {
        guard let gateway = accounts[user] else { return }
        if active != user {
            try await disconnect()
            try await gateway.authenticate(login: true)
            active = user
        }
        self.manual = manual
        message = manual ? "Manual selection" : "Smart connect"
    }

    func smartConnect() async throws {
        for user in accounts.keys.sorted() { await refresh(user) }
        guard let best = quotas.filter({ $0.value > 450 }).max(by: { $0.value < $1.value }) else {
            message = "No eligible account · Check quotas"
            return
        }
        try await connect(best.key, manual: false)
    }

    func check() {
        guard let user = active, let gateway = accounts[user] else { return }
        run("Checking session…") {
            do {
                try await gateway.check()
            } catch {
                self.active = nil
                throw error
            }
            await self.refresh(user)
            guard let left = self.quotas[user] else { throw GatewayError.quota }
            if left <= 300 && !self.manual {
                try await self.smartConnect()
            } else {
                self.message = left <= 300 ? "Low quota · Manual" : "Session verified"
            }
        }
    }
}

struct Dashboard: View {
    @StateObject private var manager = Manager()
    @Environment(\.scenePhase) private var phase
    @State private var username = ""
    @State private var password = ""
    @State private var showAbout = false

    private var name: String { username.trimmingCharacters(in: .whitespacesAndNewlines) }

    private func quota(_ user: String) -> String {
        guard let value = manager.quotas[user] else { return "Quota unavailable" }
        return value.isInfinite ? "Unlimited" : String(format: "%.0f MB left", value)
    }

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    Label(manager.active.map { "Connected · \($0)" } ?? "Disconnected",
                          systemImage: manager.active == nil ? "wifi.slash" : "wifi")
                        .font(.headline)
                    if let operation = manager.operation {
                        ProgressView(operation)
                    } else {
                        Text(manager.message).foregroundStyle(.secondary)
                    }
                    Button("Smart connect") {
                        manager.run("Checking quotas…") { try await manager.smartConnect() }
                    }
                    .buttonStyle(.borderedProminent)
                    .disabled(manager.accounts.isEmpty)
                    if manager.active != nil {
                        Button("Disconnect") {
                            manager.run("Disconnecting…") { try await manager.disconnect() }
                        }
                    }
                }
                Section("Accounts") {
                    ForEach(manager.accounts.keys.sorted(), id: \.self) { user in
                        VStack(alignment: .leading, spacing: 8) {
                            Text(user).font(.headline)
                            Text(quota(user)).monospacedDigit().foregroundStyle(.secondary)
                            if user == manager.active {
                                Text(manager.manual ? "Manual" : "Automatic").foregroundStyle(.teal)
                            } else {
                                HStack {
                                    Button("Connect") {
                                        manager.run("Connecting to \(user)…") {
                                            try await manager.connect(user, manual: true)
                                        }
                                    }
                                    Button("Remove", role: .destructive) {
                                        manager.accounts[user] = nil
                                        manager.quotas[user] = nil
                                    }
                                }.buttonStyle(.bordered)
                            }
                        }
                    }
                }
                Section("Add account") {
                    TextField("Username", text: $username).autocorrectionDisabled()
                    SecureField("Password", text: $password)
                    Button("Add account") {
                        let user = name
                        manager.accounts[user] = Gateway(user: user, password: password)
                        password = ""
                        username = ""
                        manager.run("Checking quota…") {
                            await manager.refresh(user)
                            manager.message = manager.quotas[user] == nil ? "Quota unavailable" : "Account added"
                        }
                    }
                    .disabled(name.isEmpty || password.isEmpty || manager.accounts[name] != nil)
                }
            }
            .formStyle(.grouped)
            .disabled(manager.operation != nil)
            .navigationTitle("UniGate")
            .toolbar {
                ToolbarItem(placement: .automatic) {
                    Button { showAbout = true } label: {
                        Label("About", systemImage: "info.circle")
                    }
                }
            }
            .sheet(isPresented: $showAbout) { AboutView() }
        }
        .tint(.teal)
        .task(id: phase) {
            guard phase == .active else { return }
            while !Task.isCancelled {
                manager.check()
                try? await Task.sleep(nanoseconds: 30_000_000_000)
            }
        }
    }
}

struct KaroLogoView: View {
    var body: some View {
        Canvas { ctx, size in
            let s = min(size.width, size.height) / 24.0
            let box = CGRect(x: s, y: s, width: 22 * s, height: 22 * s)
            let bg = RoundedRectangle(cornerRadius: 5.6 * s, style: .continuous).path(in: box)
            ctx.fill(bg, with: .color(Color(red: 0.04, green: 0.05, blue: 0.08)))
            ctx.stroke(bg, with: .color(Color.teal.opacity(0.6)), lineWidth: 0.8 * s)

            let kStyle = StrokeStyle(lineWidth: 1.9 * s, lineCap: .round, lineJoin: .round)
            var kPath = Path()
            kPath.move(to: CGPoint(x: 6.4 * s, y: 6.3 * s))
            kPath.addLine(to: CGPoint(x: 6.4 * s, y: 17.7 * s))
            kPath.move(to: CGPoint(x: 7.1 * s, y: 12 * s))
            kPath.addLine(to: CGPoint(x: 12.5 * s, y: 6.5 * s))
            kPath.move(to: CGPoint(x: 7.1 * s, y: 12 * s))
            kPath.addLine(to: CGPoint(x: 12.5 * s, y: 17.5 * s))
            ctx.stroke(kPath, with: .color(.white.opacity(0.92)), style: kStyle)

            let dot = CGRect(x: 10.95 * s, y: 10.95 * s, width: 2.1 * s, height: 2.1 * s)
            ctx.fill(Path(ellipseIn: dot), with: .color(.teal))

            let waveStyle = StrokeStyle(lineWidth: 1.3 * s, lineCap: .round)
            for radius in [3.4, 5.8] {
                var arc = Path()
                arc.addArc(center: CGPoint(x: 11.2 * s, y: 12 * s),
                           radius: radius * s,
                           startAngle: .degrees(-42),
                           endAngle: .degrees(42),
                           clockwise: false)
                ctx.stroke(arc, with: .color(.teal), style: waveStyle)
            }
        }
    }
}

struct AboutView: View {
    @Environment(\.dismiss) private var dismiss
    @State private var tab = 0

    private let licenseText = """
    MIT License

    Copyright (c) 2026 Karo

    Permission is hereby granted, free of charge, to any person obtaining a copy \
    of this software and associated documentation files (the "Software"), to deal \
    in the Software without restriction, including without limitation the rights \
    to use, copy, modify, merge, publish, distribute, sublicense, and/or sell \
    copies of the Software, and to permit persons to whom the Software is \
    furnished to do so, subject to the following conditions:

    The above copyright notice and this permission notice shall be included in all \
    copies or substantial portions of the Software.

    THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR \
    IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, \
    FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE \
    AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER \
    LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, \
    OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE \
    SOFTWARE.
    """

    var body: some View {
        NavigationStack {
            VStack(spacing: 16) {
                HStack(spacing: 14) {
                    KaroLogoView().frame(width: 56, height: 56)
                    VStack(alignment: .leading, spacing: 4) {
                        Text("UniGate").font(.title2.bold())
                        Text("v2.0.0 · by Karo").font(.subheadline).foregroundStyle(.teal)
                    }
                    Spacer()
                }
                .padding(.horizontal)

                Picker("Section", selection: $tab) {
                    Text("Overview").tag(0)
                    Text("License").tag(1)
                    Text("Third-Party").tag(2)
                }
                .pickerStyle(.segmented)
                .padding(.horizontal)

                ScrollView {
                    if tab == 0 {
                        VStack(alignment: .leading, spacing: 10) {
                            Text("Campus Wi-Fi & quota manager for Urmia University, crafted by Karo.")
                            Divider()
                            LabeledContent("Creator", value: "Karo")
                            LabeledContent("License", value: "MIT License")
                            LabeledContent("Storage", value: "In-memory session")
                            if let url = URL(string: "https://github.com/Its-Karo/UniGate") {
                                Link("Project Repository (GitHub)", destination: url)
                                    .foregroundStyle(.teal)
                            }
                        }
                        .padding()
                    } else if tab == 1 {
                        Text(licenseText)
                            .font(.caption.monospaced())
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .padding()
                    } else {
                        Text("Built natively with Swift, SwiftUI, and Foundation on Apple platforms.")
                            .font(.callout)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .padding()
                    }
                }
            }
            .padding(.top)
            .navigationTitle("About UniGate")
            .toolbar {
                ToolbarItem(placement: .confirmationAction) {
                    Button("Done") { dismiss() }
                }
            }
        }
        .frame(minWidth: 380, minHeight: 420)
        .tint(.teal)
    }
}
