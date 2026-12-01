// Unity chooses and interrupts cues. Use the same interface language for speech.
#import <AVFoundation/AVFoundation.h>
#import <QuartzCore/QuartzCore.h>

extern "C" int32_t RC_DynoInterfaceUsesEnglish(void);

@interface RCReachSpeaker : NSObject <AVSpeechSynthesizerDelegate>
@property(nonatomic,strong) AVSpeechSynthesizer *synth;
@property(nonatomic,strong) AVSpeechUtterance *current;
@property(nonatomic) double fallbackAt;
@end
@implementation RCReachSpeaker
- (instancetype)init {
    if ((self = [super init])) {
        self.synth = [AVSpeechSynthesizer new];
        self.synth.delegate = self;
    }
    return self;
}
- (void)speechSynthesizer:(AVSpeechSynthesizer *)s didFinishSpeechUtterance:(AVSpeechUtterance *)utterance {
    if (utterance == self.current) self.current = nil;
}
- (void)stop {
    self.current = nil;
    [self.synth stopSpeakingAtBoundary:AVSpeechBoundaryImmediate];
}
@end

static RCReachSpeaker *speaker() {
    static RCReachSpeaker *instance;
    static dispatch_once_t once;
    dispatch_once(&once, ^{ instance = [RCReachSpeaker new]; });
    return instance;
}
// Called synchronously on Unity's player main thread, before its spatial earcon.
extern "C" void RC_ReachStopSpeech() { [speaker() stop]; }
extern "C" void RC_ReachSpeak(const char *text) {
    RCReachSpeaker *voice = speaker();
    [voice stop];
    NSString *line = [NSString stringWithUTF8String:text];
    AVSpeechUtterance *utterance = [AVSpeechUtterance speechUtteranceWithString:line];
    voice.current = utterance;
    voice.fallbackAt = CACurrentMediaTime() + MAX(2., line.length * 0.14);
    utterance.voice = [AVSpeechSynthesisVoice voiceWithLanguage:RC_DynoInterfaceUsesEnglish() ? @"en-US" : @"ko-KR"];
    utterance.rate = AVSpeechUtteranceDefaultSpeechRate * 0.9f;
    if (utterance.voice) [voice.synth speakUtterance:utterance];
}
extern "C" int RC_ReachSpeechFinished() {
    RCReachSpeaker *voice = speaker();
    return !voice.current || (!voice.synth.isSpeaking && !voice.synth.isPaused && CACurrentMediaTime() >= voice.fallbackAt);
}
