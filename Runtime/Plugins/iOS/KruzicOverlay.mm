// Kružić over a running game on iPhone and iPad: a see-through web view with the overlay page.
// The messages are described in packages/overlay/src/bridge.ts of the platform. Only the few
// functions at the end know about Unity. Everything runs on the main thread.
#import <AuthenticationServices/AuthenticationServices.h>
#import <CommonCrypto/CommonDigest.h>
#import <Network/Network.h>
#import <Security/Security.h>
#import <UIKit/UIKit.h>
#import <WebKit/WebKit.h>

#if !__has_feature(objc_arc)
#error "Turn on -fobjc-arc for this file (it is in its .meta)"
#endif

static NSString *const kPageURL = @"https://www.kruzic.rs/overlay/v1";
static NSString *const kPageFile = @"kruzic-overlay.html";
static NSString *const kStore = @"rs.kruzic.overlay";
/// A page that hasn't said hello by then is broken; the one that came with the game replaces it.
static const int64_t kHelloSeconds = 15;

typedef void (^KruzicToGame)(NSString *json);

/// The web view without anything that gives a browser away.
@interface KruzicWebView : WKWebView
@end

@implementation KruzicWebView
/// No bar with arrows and "Done" above the keyboard.
- (UIView *)inputAccessoryView {
    return nil;
}
- (void)safeAreaInsetsDidChange {
    [super safeAreaInsetsDidChange];
    [NSNotificationCenter.defaultCenter postNotificationName:@"KruzicInsets" object:self];
}
@end

@interface KruzicOverlay : NSObject <WKScriptMessageHandler, WKNavigationDelegate, ASAuthorizationControllerDelegate,
                                     ASAuthorizationControllerPresentationContextProviding,
                                     ASWebAuthenticationPresentationContextProviding>
@end

@implementation KruzicOverlay {
    UIViewController *_game;
    NSString *_gameId;
    KruzicToGame _toGame;
    KruzicWebView *_web;
    NSUserDefaults *_store;
    NSMutableArray<NSString *> *_waiting;
    NSString *_gameReady;
    BOOL _ready;
    BOOL _open;
    BOOL _online;
    int _crashes;
    CGFloat _keyboard;
    nw_path_monitor_t _network;
    // The sign-in that is on screen
    NSNumber *_signInId;
    ASAuthorizationController *_apple;
    ASWebAuthenticationSession *_browser;
}

- (instancetype)initOver:(UIViewController *)game gameId:(NSString *)gameId toGame:(KruzicToGame)toGame {
    self = [super init];
    _game = game;
    _gameId = gameId;
    _toGame = toGame;
    _online = YES;
    _waiting = [NSMutableArray new];
    _store = [[NSUserDefaults alloc] initWithSuiteName:kStore];
    [self dropPageOfOlderGame];
    [self watch];
    [self load];
    [self updatePage];
    return self;
}

/// A message from the game: {type, requestId, payload}.
- (void)send:(NSString *)message {
    // Said once; a page that had to start again must hear it too
    BOOL gameReady = [message hasPrefix:@"{\"type\":\"GAME_READY\""];
    if (gameReady) _gameReady = message;
    NSString *json = [NSString stringWithFormat:@"{\"t\":\"sdk\",\"message\":%@}", message];
    if (_ready)
        [self tellJSON:json];
    else if (!gameReady)
        [_waiting addObject:json];
}

#pragma mark - The page

- (void)load {
    _ready = NO;
    WKWebViewConfiguration *config = [WKWebViewConfiguration new];
    config.websiteDataStore = WKWebsiteDataStore.nonPersistentDataStore; // the page keeps its things through us
    config.allowsInlineMediaPlayback = YES;
    if (@available(iOS 17.0, *)) config.preferences.inactiveSchedulingPolicy = WKInactiveSchedulingPolicyNone;
    [config.userContentController addScriptMessageHandler:self name:@"kruzic"];

    UIView *over = _game.view;
    _web = [[KruzicWebView alloc] initWithFrame:over.bounds configuration:config];
    _web.autoresizingMask = UIViewAutoresizingFlexibleWidth | UIViewAutoresizingFlexibleHeight;
    _web.navigationDelegate = self;
    _web.opaque = NO;
    _web.backgroundColor = UIColor.clearColor;
    _web.scrollView.backgroundColor = UIColor.clearColor;
    _web.scrollView.scrollEnabled = NO; // the lists inside scroll on their own
    _web.scrollView.bounces = NO;
    _web.scrollView.contentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentNever;
    _web.allowsLinkPreview = NO;
#if DEBUG
    if (@available(iOS 16.4, *)) _web.inspectable = YES;
#endif
    [over addSubview:_web];
    [self setView:@"hidden"];
    [self layout];
    [_web loadHTMLString:[self readPage] baseURL:[NSURL URLWithString:kPageURL]];

    __weak KruzicWebView *loading = _web;
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, kHelloSeconds * (int64_t)NSEC_PER_SEC), dispatch_get_main_queue(), ^{
        if (self->_ready || !loading || loading != self->_web || ![self dropDownloadedPage]) return;
        NSLog(@"[Kruzic SDK] The downloaded page did not start, using the one from the game");
        [self remove];
        [self load];
    });
}

- (void)remove {
    // The configuration holds its handler, and the handler is us
    [_web.configuration.userContentController removeScriptMessageHandlerForName:@"kruzic"];
    [_web removeFromSuperview];
    _web = nil;
    _ready = NO;
}

- (void)layout {
    CGRect frame = _game.view.bounds;
    frame.size.height -= _keyboard; // the page ends above the keyboard
    _web.frame = frame;
}

- (void)tellJSON:(NSString *)json {
    [_web evaluateJavaScript:[NSString stringWithFormat:@"window.kruzicOverlay(%@);0", json] completionHandler:nil];
}

- (void)tell:(NSDictionary *)message {
    if (_ready) [self tellJSON:[self json:message]];
}

- (NSString *)json:(NSDictionary *)value {
    NSData *data = [NSJSONSerialization dataWithJSONObject:value options:0 error:nil];
    return [[NSString alloc] initWithData:data encoding:NSUTF8StringEncoding];
}

- (void)userContentController:(WKUserContentController *)controller didReceiveScriptMessage:(WKScriptMessage *)message {
    if (message.webView != _web || ![message.body isKindOfClass:NSString.class]) return;
    NSString *json = message.body;
    NSDictionary *m = [NSJSONSerialization JSONObjectWithData:[json dataUsingEncoding:NSUTF8StringEncoding] options:0 error:nil];
    if (![m isKindOfClass:NSDictionary.class]) return;
    NSString *t = m[@"t"];
    if ([t isEqual:@"hello"]) [self begin];
    else if ([t isEqual:@"sdk"] || [t isEqual:@"restart"]) _toGame(json);
    else if ([t isEqual:@"view"]) [self setView:m[@"mode"]];
    else if ([t isEqual:@"token"]) [self keepToken:[self text:m[@"token"]]];
    else if ([t isEqual:@"store"]) [self keep:[self text:m[@"value"]] under:m[@"key"]];
    else if ([t isEqual:@"signIn"]) [self signIn:m];
    else if ([t isEqual:@"open"]) [self openOutside:[NSURL URLWithString:m[@"url"]]];
    else if ([t isEqual:@"haptic"]) [self haptic:m[@"style"]];
    else if ([t isEqual:@"share"]) [self share:m[@"text"] id:m[@"id"]];
    // anything else is from a newer page
}

/// nil for JSON's null.
- (NSString *)text:(id)value {
    return [value isKindOfClass:NSString.class] ? value : nil;
}

- (void)begin {
    NSDictionary *saved = [_store dictionaryForKey:@"items"] ?: @{};
    _ready = YES;
    [self tell:@{
        @"t": @"init",
        @"gameId": _gameId,
        @"appId": NSBundle.mainBundle.bundleIdentifier,
        @"platform": @"ios",
        @"token": [self token] ?: NSNull.null,
        @"store": saved,
        @"insets": [self insets],
        @"online": @(_online),
        @"signIn": @[ @"apple", @"browser" ],
    }];
    for (NSString *json in _waiting) [self tellJSON:json];
    [_waiting removeAllObjects];
    if (_gameReady) [self tellJSON:[NSString stringWithFormat:@"{\"t\":\"sdk\",\"message\":%@}", _gameReady]];
}

/// "open" takes all touches, "notice" only shows, "hidden" costs the game nothing.
- (void)setView:(NSString *)mode {
    _open = [mode isEqual:@"open"];
    _web.hidden = [mode isEqual:@"hidden"];
    _web.userInteractionEnabled = _open;
    if (_open) [_game.view bringSubviewToFront:_web];
    else [_web endEditing:YES];
}

- (void)webView:(WKWebView *)web decidePolicyForNavigationAction:(WKNavigationAction *)action
    decisionHandler:(void (^)(WKNavigationActionPolicy))decide {
    if (action.navigationType == WKNavigationTypeOther && [action.request.URL.absoluteString isEqual:kPageURL]) {
        decide(WKNavigationActionPolicyAllow);
        return;
    }
    decide(WKNavigationActionPolicyCancel);
    if (action.navigationType == WKNavigationTypeLinkActivated) [self openOutside:action.request.URL];
}

/// iOS closes the page's process when memory runs out. The game goes on, so the page starts again.
- (void)webViewWebContentProcessDidTerminate:(WKWebView *)web {
    [self remove];
    _crashes++;
    if (_crashes < 4) [self load];
}

#pragma mark - The page's file

- (NSURL *)downloadedPage {
    NSURL *folder = [NSFileManager.defaultManager URLForDirectory:NSApplicationSupportDirectory
                                                         inDomain:NSUserDomainMask
                                                appropriateForURL:nil
                                                           create:YES
                                                            error:nil];
    return [folder URLByAppendingPathComponent:kPageFile];
}

- (NSString *)readPage {
    NSString *page = [NSString stringWithContentsOfURL:[self downloadedPage] encoding:NSUTF8StringEncoding error:nil];
    if (page) return page;
    // Put there by Editor/KruzicOverlayIOS.cs
    NSString *path = [NSBundle.mainBundle.bundlePath stringByAppendingPathComponent:[@"Data/Raw" stringByAppendingPathComponent:kPageFile]];
    return [NSString stringWithContentsOfFile:path encoding:NSUTF8StringEncoding error:nil] ?: @"";
}

/// NO when there was none.
- (BOOL)dropDownloadedPage {
    [_store removeObjectForKey:@"etag"];
    return [NSFileManager.defaultManager removeItemAtURL:[self downloadedPage] error:nil];
}

/// An updated game may bring a newer page than the one it downloaded before.
- (void)dropPageOfOlderGame {
    NSString *version = [NSBundle.mainBundle objectForInfoDictionaryKey:@"CFBundleVersion"] ?: @"";
    if ([version isEqual:[_store stringForKey:@"version"]]) return;
    [self dropDownloadedPage];
    [_store setObject:version forKey:@"version"];
}

/// For the next launch; a page never changes under a running game.
- (void)updatePage {
    NSMutableURLRequest *request = [NSMutableURLRequest requestWithURL:[NSURL URLWithString:kPageURL]
                                                          cachePolicy:NSURLRequestReloadIgnoringLocalCacheData
                                                      timeoutInterval:30];
    NSURL *file = [self downloadedPage];
    NSString *etag = [_store stringForKey:@"etag"];
    if (etag && [file checkResourceIsReachableAndReturnError:nil]) [request setValue:etag forHTTPHeaderField:@"If-None-Match"];
    [[NSURLSession.sharedSession dataTaskWithRequest:request completionHandler:^(NSData *data, NSURLResponse *response, NSError *error) {
        NSHTTPURLResponse *http = (NSHTTPURLResponse *)response;
        if (error || http.statusCode != 200) return;
        NSString *html = [[NSString alloc] initWithData:data encoding:NSUTF8StringEncoding];
        if (![html containsString:@"kruzicOverlay"]) return;
        dispatch_async(dispatch_get_main_queue(), ^{
            if (![data writeToURL:file atomically:YES]) return;
            [self->_store setObject:[http valueForHTTPHeaderField:@"ETag"] forKey:@"etag"];
        });
    }] resume];
}

#pragma mark - What the page keeps

- (void)keep:(NSString *)value under:(NSString *)key {
    NSMutableDictionary *items = [([_store dictionaryForKey:@"items"] ?: @{}) mutableCopy];
    items[key] = value;
    [_store setObject:items forKey:@"items"];
}

- (NSMutableDictionary *)tokenQuery {
    return [@{
        (__bridge id)kSecClass: (__bridge id)kSecClassGenericPassword,
        (__bridge id)kSecAttrService: kStore,
        (__bridge id)kSecAttrAccount: @"token",
    } mutableCopy];
}

- (NSString *)token {
    NSMutableDictionary *query = [self tokenQuery];
    query[(__bridge id)kSecReturnData] = @YES;
    CFTypeRef found = NULL;
    if (SecItemCopyMatching((__bridge CFDictionaryRef)query, &found) != errSecSuccess) return nil;
    return [[NSString alloc] initWithData:(__bridge_transfer NSData *)found encoding:NSUTF8StringEncoding];
}

- (void)keepToken:(NSString *)token {
    NSMutableDictionary *item = [self tokenQuery];
    SecItemDelete((__bridge CFDictionaryRef)item);
    if (!token) return;
    item[(__bridge id)kSecValueData] = [token dataUsingEncoding:NSUTF8StringEncoding];
    item[(__bridge id)kSecAttrAccessible] = (__bridge id)kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly;
    OSStatus status = SecItemAdd((__bridge CFDictionaryRef)item, NULL);
    if (status != errSecSuccess) NSLog(@"[Kruzic SDK] Keychain: %d", (int)status);
}

#pragma mark - The phone

- (NSDictionary *)insets {
    UIEdgeInsets i = _game.view.safeAreaInsets;
    return @{ @"top": @(i.top), @"right": @(i.right), @"bottom": @(_keyboard > 0 ? 0 : i.bottom), @"left": @(i.left) };
}

- (void)watch {
    NSNotificationCenter *center = NSNotificationCenter.defaultCenter;
    [center addObserver:self selector:@selector(insetsChanged) name:@"KruzicInsets" object:nil];
    [center addObserver:self selector:@selector(cameBack) name:UIApplicationWillEnterForegroundNotification object:nil];
    [center addObserver:self selector:@selector(wentAway) name:UIApplicationDidEnterBackgroundNotification object:nil];
    [center addObserver:self selector:@selector(keyboardMoved:) name:UIKeyboardWillChangeFrameNotification object:nil];

    _network = nw_path_monitor_create();
    nw_path_monitor_set_queue(_network, dispatch_get_main_queue());
    nw_path_monitor_set_update_handler(_network, ^(nw_path_t path) {
        BOOL online = nw_path_get_status(path) == nw_path_status_satisfied;
        if (online == self->_online) return;
        self->_online = online;
        [self tell:@{ @"t": @"online", @"online": @(online) }];
    });
    nw_path_monitor_start(_network);
}

- (void)insetsChanged {
    [self layout];
    [self tell:@{ @"t": @"insets", @"insets": [self insets] }];
}

- (void)cameBack {
    [self tell:@{ @"t": @"active", @"active": @YES }];
}

- (void)wentAway {
    [self tell:@{ @"t": @"active", @"active": @NO }];
}

- (void)keyboardMoved:(NSNotification *)note {
    // The game's own keyboard is none of our business
    if (!_open && _keyboard == 0) return;
    CGRect end = [note.userInfo[UIKeyboardFrameEndUserInfoKey] CGRectValue];
    CGRect inGame = [_game.view convertRect:end fromView:nil];
    CGFloat height = _open ? MAX(0, CGRectGetMaxY(_game.view.bounds) - CGRectGetMinY(inGame)) : 0;
    if (height == _keyboard) return;
    _keyboard = height;
    [self insetsChanged];
}

- (void)openOutside:(NSURL *)url {
    if ([url.scheme isEqual:@"https"]) [UIApplication.sharedApplication openURL:url options:@{} completionHandler:nil];
}

- (void)haptic:(NSString *)style {
    if ([style isEqual:@"selection"]) {
        [[UISelectionFeedbackGenerator new] selectionChanged];
        return;
    }
    NSDictionary<NSString *, NSNumber *> *notes = @{
        @"success": @(UINotificationFeedbackTypeSuccess),
        @"warning": @(UINotificationFeedbackTypeWarning),
        @"error": @(UINotificationFeedbackTypeError),
    };
    if (notes[style]) {
        [[UINotificationFeedbackGenerator new] notificationOccurred:(UINotificationFeedbackType)notes[style].integerValue];
        return;
    }
    UIImpactFeedbackStyle impact = [style isEqual:@"heavy"]    ? UIImpactFeedbackStyleHeavy
                                   : [style isEqual:@"medium"] ? UIImpactFeedbackStyleMedium
                                                               : UIImpactFeedbackStyleLight;
    [[[UIImpactFeedbackGenerator alloc] initWithStyle:impact] impactOccurred];
}

- (void)share:(NSString *)text id:(NSNumber *)shareId {
    UIActivityViewController *sheet = [[UIActivityViewController alloc] initWithActivityItems:@[ text ] applicationActivities:nil];
    sheet.completionWithItemsHandler = ^(UIActivityType type, BOOL done, NSArray *items, NSError *error) {
        [self tell:@{ @"t": @"shared", @"id": shareId, @"done": @(done) }];
    };
    // An iPad shows it as a bubble that must point at something
    sheet.popoverPresentationController.sourceView = _game.view;
    sheet.popoverPresentationController.sourceRect = CGRectMake(CGRectGetMidX(_game.view.bounds), CGRectGetMidY(_game.view.bounds), 1, 1);
    sheet.popoverPresentationController.permittedArrowDirections = 0;
    [_game presentViewController:sheet animated:YES completion:nil];
}

#pragma mark - Sign-in

- (void)signIn:(NSDictionary *)m {
    [_browser cancel];
    _signInId = m[@"id"];
    if ([m[@"way"] isEqual:@"apple"]) {
        ASAuthorizationAppleIDRequest *request = [[ASAuthorizationAppleIDProvider new] createRequest];
        request.requestedScopes = @[ ASAuthorizationScopeFullName, ASAuthorizationScopeEmail ];
        _apple = [[ASAuthorizationController alloc] initWithAuthorizationRequests:@[ request ]];
        _apple.delegate = self;
        _apple.presentationContextProvider = self;
        [_apple performRequests];
    } else if ([m[@"way"] isEqual:@"browser"]) {
        [self signInWithBrowser:m];
    } else {
        [self signInFailed:@"unavailable" id:_signInId];
    }
}

- (void)authorizationController:(ASAuthorizationController *)controller didCompleteWithAuthorization:(ASAuthorization *)authorization {
    ASAuthorizationAppleIDCredential *apple = (ASAuthorizationAppleIDCredential *)authorization.credential;
    NSString *idToken = [apple isKindOfClass:ASAuthorizationAppleIDCredential.class] && apple.identityToken
                            ? [[NSString alloc] initWithData:apple.identityToken encoding:NSUTF8StringEncoding]
                            : nil;
    if (!idToken) {
        [self signInFailed:@"failed" id:_signInId];
        return;
    }
    NSMutableDictionary *answer = [@{ @"t": @"signIn", @"id": _signInId, @"ok": @YES, @"idToken": idToken } mutableCopy];
    // Apple gives the name only the first time
    NSString *name = apple.fullName ? [NSPersonNameComponentsFormatter localizedStringFromPersonNameComponents:apple.fullName
                                                                                                         style:NSPersonNameComponentsFormatterStyleDefault
                                                                                                       options:0]
                                    : @"";
    if (name.length) answer[@"name"] = name;
    [self tell:answer];
}

- (void)authorizationController:(ASAuthorizationController *)controller didCompleteWithError:(NSError *)error {
    NSLog(@"[Kruzic SDK] Sign in with Apple: %@", error);
    [self signInFailed:error.code == ASAuthorizationErrorCanceled ? @"cancelled" : @"failed" id:_signInId];
}

/// The system's own browser sheet, with the player's sign-ins from Safari.
- (void)signInWithBrowser:(NSDictionary *)m {
    NSNumber *signInId = m[@"id"];
    NSString *verifier = [self randomText];
    NSURL *url = [NSURL URLWithString:[NSString stringWithFormat:@"%@&challenge=%@", m[@"url"], [self challengeOf:verifier]]];
    _browser = [[ASWebAuthenticationSession alloc]
              initWithURL:url
        callbackURLScheme:m[@"scheme"]
        completionHandler:^(NSURL *back, NSError *error) {
            dispatch_async(dispatch_get_main_queue(), ^{
                NSString *code = nil;
                if (back) {
                    for (NSURLQueryItem *item in [NSURLComponents componentsWithURL:back resolvingAgainstBaseURL:NO].queryItems)
                        if ([item.name isEqual:@"code"]) code = item.value;
                }
                if (code) [self tell:@{ @"t": @"signIn", @"id": signInId, @"ok": @YES, @"code": code, @"verifier": verifier }];
                else [self signInFailed:error.code == ASWebAuthenticationSessionErrorCodeCanceledLogin ? @"cancelled" : @"failed" id:signInId];
            });
        }];
    _browser.presentationContextProvider = self;
    if (![_browser start]) [self signInFailed:@"unavailable" id:signInId];
}

- (void)signInFailed:(NSString *)error id:(NSNumber *)signInId {
    [self tell:@{ @"t": @"signIn", @"id": signInId, @"ok": @NO, @"error": error }];
}

- (ASPresentationAnchor)presentationAnchorForAuthorizationController:(ASAuthorizationController *)controller {
    return _game.view.window;
}

- (ASPresentationAnchor)presentationAnchorForWebAuthenticationSession:(ASWebAuthenticationSession *)session {
    return _game.view.window;
}

- (NSString *)randomText {
    uint8_t bytes[32];
    if (SecRandomCopyBytes(kSecRandomDefault, sizeof bytes, bytes) != errSecSuccess) abort();
    return [self base64URL:[NSData dataWithBytes:bytes length:sizeof bytes]];
}

- (NSString *)challengeOf:(NSString *)verifier {
    NSData *data = [verifier dataUsingEncoding:NSASCIIStringEncoding];
    uint8_t hash[CC_SHA256_DIGEST_LENGTH];
    CC_SHA256(data.bytes, (CC_LONG)data.length, hash);
    return [self base64URL:[NSData dataWithBytes:hash length:sizeof hash]];
}

- (NSString *)base64URL:(NSData *)data {
    NSString *text = [data base64EncodedStringWithOptions:0];
    text = [text stringByReplacingOccurrencesOfString:@"+" withString:@"-"];
    text = [text stringByReplacingOccurrencesOfString:@"/" withString:@"_"];
    return [text stringByReplacingOccurrencesOfString:@"=" withString:@""];
}

@end

#pragma mark - Unity (Runtime/Overlay/KruzicOverlay.cs)

extern "C" {

UIViewController *UnityGetGLViewController(void);
void UnitySendMessage(const char *object, const char *method, const char *message);

static KruzicOverlay *overlay;

/// False when the build has no game id: this game doesn't use the overlay.
bool KruzicOverlayStart(const char *object, const char *method) {
    if (overlay) return true;
    NSString *gameId = [NSBundle.mainBundle objectForInfoDictionaryKey:@"KruzicGameId"];
    if (!gameId.length) return false;
    NSString *to = @(object), *with = @(method);
    overlay = [[KruzicOverlay alloc] initOver:UnityGetGLViewController()
                                       gameId:gameId
                                       toGame:^(NSString *json) {
                                           UnitySendMessage(to.UTF8String, with.UTF8String, json.UTF8String);
                                       }];
    return true;
}

void KruzicOverlaySend(const char *message) {
    [overlay send:@(message)];
}
}
