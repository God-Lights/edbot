import Foundation
#if canImport(FoundationNetworking)
import FoundationNetworking
#endif

/// GL Account로 로그인한 사용자. 이메일은 서버가 내려 주지 않는다.
public struct AuthUser: Codable, Equatable, Sendable {
    /// 사용자 식별자(UUID). 이메일, 아이디, 닉네임은 바뀔 수 있어서 이 값을 쓴다.
    public let id: String
    public let username: String
    public let nickname: String
    public let emailVerified: Bool
}

public struct LoginStart: Codable, Equatable, Sendable {
    public let loginId: String
    /// 브라우저로 열 주소. "로그인하기" 버튼을 눌렀을 때만 연다.
    public let loginUrl: String
    public let expiresInSeconds: Int
}

public enum LoginPoll: Equatable, Sendable {
    case pending
    /// 로그인 요청이 만료되었거나 없다.
    case expired
    /// 승인됨. 게임 세션 토큰은 이 순간에 한 번만 받는다.
    case approved(token: String, user: AuthUser)
}

/// GL Account 로그인(기기 로그인). 브라우저에서 로그인하는 동안 앱이 기다렸다가 토큰을 받는다.
/// 로그인·회원가입 화면은 account.officialgl.com 에서 처리하고 앱에서는 만들지 않는다.
public struct AuthClient: Sendable {
    public let baseURL: URL
    private let http: HTTPTransport

    public init(baseURL: URL, http: HTTPTransport = URLSessionTransport()) {
        self.baseURL = baseURL
        self.http = http
    }

    public func start() async throws -> LoginStart {
        let (data, status) = try await http.send(Http.request(baseURL, "/api/auth/start", method: "POST"))
        guard (200..<300).contains(status) else {
            // 서버가 이유를 알려 주면(GL 연결 서버: 공식 서버에 연결할 수 없음 등) 그 말을 보여 준다
            if let reason = try? JSONDecoder().decode(ServerReason.self, from: data), let message = reason.message, !message.isEmpty {
                throw LoginStartError(message: message, detail: reason.detail)
            }
            throw ApiError.status(status)
        }
        guard let start = try? JSONDecoder().decode(LoginStart.self, from: data), !start.loginId.isEmpty else {
            throw ApiError.badResponse
        }
        return start
    }

    private struct ServerReason: Decodable {
        let message: String?
        let detail: String?
    }

    private struct PollBody: Decodable {
        let token: String?
        let user: AuthUser?
    }

    public func poll(loginId: String) async throws -> LoginPoll {
        let escaped = loginId.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed) ?? loginId
        let (data, status) = try await http.send(Http.request(baseURL, "/api/auth/poll?id=" + escaped))
        if status == 404 { return .expired }
        if status == 202 { return .pending }
        guard (200..<300).contains(status) else { throw ApiError.status(status) }
        guard let body = try? JSONDecoder().decode(PollBody.self, from: data),
              let token = body.token, !token.isEmpty, let user = body.user else { throw ApiError.badResponse }
        return .approved(token: token, user: user)
    }

    /// 앱이 브라우저로 나갔다 돌아오면 iOS 가 그동안 앱을 멈추고 연결을 끊는다. 돌아온 첫 요청이
    /// "The network connection was lost"(-1005) 같은 오류로 실패하는 일이 흔해서, 이런 일시적인 오류는 다시 시도해도 된다.
    public static func isTransient(_ error: Error) -> Bool {
        if let url = error as? URLError {
            switch url.code {
            case .networkConnectionLost, .timedOut, .notConnectedToInternet, .cannotConnectToHost, .cannotFindHost,
                 .dnsLookupFailed, .dataNotAllowed, .secureConnectionFailed, .resourceUnavailable:
                return true
            default:
                return false
            }
        }
        if case let ApiError.status(code) = error { return code >= 500 }
        return false
    }

    /// 브라우저에서 승인할 때까지 기다린다. 승인되면 `.approved`, 만료되었거나 시간이 다 되면 `.expired`.
    /// 일시적인 네트워크 오류(isTransient)는 계속 다시 시도하고, 연달아 maxFailures 번 실패하면 그 오류를 던진다.
    /// 앱이 멈춰 있던 동안 시간이 흘러도 마감(timeout)은 지킨다. 취소되면 CancellationError.
    public func waitForApproval(
        loginId: String,
        timeout: TimeInterval,
        interval: TimeInterval = 2,
        maxFailures: Int = 30,
        sleep: @Sendable (TimeInterval) async throws -> Void = { try await Task.sleep(nanoseconds: UInt64($0 * 1_000_000_000)) },
        now: @Sendable () -> Date = { Date() }
    ) async throws -> LoginPoll {
        let deadline = now().addingTimeInterval(timeout)
        var failures = 0
        while now() < deadline {
            try Task.checkCancellation()
            try await sleep(interval)
            do {
                switch try await poll(loginId: loginId) {
                case .pending:
                    failures = 0
                case .expired:
                    return .expired
                case let .approved(token, user):
                    return .approved(token: token, user: user)
                }
            } catch is CancellationError {
                throw CancellationError()
            } catch {
                failures += 1
                guard Self.isTransient(error), failures < maxFailures else { throw error }
            }
        }
        return .expired
    }

    private struct MeBody: Decodable { let user: AuthUser }

    /// 토큰이 아직 유효한지 확인하고 사용자를 돌려준다. 만료되었으면 nil.
    public func me(token: String) async throws -> AuthUser? {
        let (data, status) = try await http.send(Http.request(baseURL, "/api/auth/me", token: token))
        if status == 401 { return nil }
        guard (200..<300).contains(status) else { throw ApiError.status(status) }
        return try? JSONDecoder().decode(MeBody.self, from: data).user
    }

    public func logout(token: String) async throws {
        _ = try await http.send(Http.request(baseURL, "/api/auth/logout", method: "POST", token: token))
    }
}

/// 서버가 로그인을 시작하지 못한 이유 (보여 줄 말과, 원인을 찾을 때 쓰는 자세한 내용)
public struct LoginStartError: LocalizedError, Equatable, Sendable {
    public let message: String
    public let detail: String?
    public var errorDescription: String? {
        if let detail, !detail.isEmpty { return "\(message) (\(detail))" }
        return message
    }
}
