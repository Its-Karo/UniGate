import Foundation

enum GatewayError: String, LocalizedError {
    case response = "Unexpected gateway response"
    case login = "Login rejected"
    case logout = "Logout unconfirmed"
    case quota = "Quota unavailable"

    var errorDescription: String? { rawValue }
}

final class Gateway: NSObject, URLSessionTaskDelegate, @unchecked Sendable {
    private let host = "https://gate1.urmia.ac.ir"
    private let user: String
    private let password: String
    private var token: String?
    private let session = URLSession(configuration: .ephemeral)

    init(user: String, password: String) {
        self.user = user
        self.password = password
        super.init()
    }

    func urlSession(_ session: URLSession, task: URLSessionTask,
                    willPerformHTTPRedirection response: HTTPURLResponse,
                    newRequest request: URLRequest,
                    completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }

    private func request(_ path: String, fields: [String: String] = [:],
                         headers: [String: String] = [:]) async throws -> String {
        guard let url = URL(string: host + path) else { throw GatewayError.response }
        var request = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 10)
        request.allHTTPHeaderFields = headers
        if !fields.isEmpty {
            var form = URLComponents()
            form.queryItems = fields.map { URLQueryItem(name: $0.key, value: $0.value) }
            request.httpMethod = "POST"
            request.httpBody = form.percentEncodedQuery?.replacingOccurrences(of: "+", with: "%2B").data(using: .utf8)
            request.setValue("application/x-www-form-urlencoded", forHTTPHeaderField: "Content-Type")
        }
        let (data, response) = try await session.data(for: request, delegate: self)
        guard let http = response as? HTTPURLResponse, http.statusCode == 200 else {
            throw GatewayError.response
        }
        return String(decoding: data, as: UTF8.self)
    }

    private var stamp: String { String(Int(Date().timeIntervalSince1970 * 1000)) }

    func authenticate(login: Bool) async throws {
        var fields = ["username": user, "mode": login ? "191" : "193", "producttype": "0", "a": stamp]
        if login { fields["password"] = password }
        let xml = try await request(login ? ":8090/login.xml" : ":8090/logout.xml", fields: fields)
        let status = try capture(#"<status>\s*(?:<!\[CDATA\[)?(\w+)"#, in: xml)
        guard status == (login ? "LIVE" : "LOGIN") else {
            throw login ? GatewayError.login : GatewayError.logout
        }
    }

    func check() async throws {
        let name = user.lowercased().addingPercentEncoding(withAllowedCharacters: .alphanumerics) ?? ""
        let xml = try await request(":8090/live?mode=192&username=\(name)&a=\(stamp)&producttype=0")
        let answer = try capture(#"<ack>\s*(?:<!\[CDATA\[)?(\w+)"#, in: xml)
        if answer == "nack" || answer == "login_again" {
            try await authenticate(login: true)
        } else if answer != "ack" {
            throw GatewayError.response
        }
    }

    private func capture(_ pattern: String, in text: String) throws -> String {
        let regex = try NSRegularExpression(pattern: pattern, options: [.dotMatchesLineSeparators])
        guard let match = regex.firstMatch(in: text, range: NSRange(text.startIndex..., in: text)),
              let range = Range(match.range(at: 1), in: text) else { throw GatewayError.response }
        return String(text[range])
    }

    private func size(_ cell: String) throws -> Double {
        if cell.contains("NAWithDot") || cell.contains("N.A") { return .infinity }
        let text = cell.replacingOccurrences(of: "<[^>]*>", with: "", options: .regularExpression)
        let value = try capture(#"(\d[\d,.]*)"#, in: text).replacingOccurrences(of: ",", with: "")
        guard let number = Double(value) else { throw GatewayError.quota }
        if cell.contains("GB") { return number * 1024 }
        if cell.contains("TB") { return number * 1048576 }
        if cell.contains("KB") { return number / 1024 }
        return number
    }

    func quota() async throws -> Double {
        let portal = ":8450/userportal/"
        let index = portal + "webpages/myaccount/index.jsp"
        var headers = ["Referer": host + index, "X-Requested-With": "XMLHttpRequest"]
        if token == nil {
            let data = try JSONEncoder().encode(["username": user, "password": password, "languageid": "1"])
            let fields = ["mode": "451", "json": String(decoding: data, as: UTF8.self),
                          "__RequestType": "ajax", "t": stamp]
            let auth = try await request(portal + "Controller", fields: fields, headers: headers)
            guard try capture(#""status"\s*:\s*"?(\d+)"#, in: auth) == "200" else { throw GatewayError.login }
            let page = try await request(index)
            token = try capture(#"c\$rFt0k3n\s*=\s*'([^']+)'"#, in: page)
        }
        headers["X-CSRF-Token"] = token
        let html = try await request(portal + "webpages/myaccount/AccountStatus.jsp?popup=0&t=\(stamp)", headers: headers)
        guard let row = try? capture("Language.CycleDownloadedData(.*?)</tr>", in: html) else {
            token = nil
            throw GatewayError.quota
        }
        let cells = row.components(separatedBy: "<td").dropFirst().compactMap { try? capture("^[^>]*>(.*?)</td>", in: $0) }
        guard cells.count >= 5 else { throw GatewayError.quota }
        let total = try size(cells[0])
        let left = try size(cells[4])
        if total.isFinite && left.isInfinite {
            let used = try size(cells[3])
            guard used.isFinite else { throw GatewayError.quota }
            return max(0, total - used)
        }
        return left
    }
}
