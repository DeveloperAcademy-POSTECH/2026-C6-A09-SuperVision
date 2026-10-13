//
//  ReplaySessionChecks.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import Foundation

@MainActor enum ReplaySessionChecks {
    static func run() {
        let patient = DemoFixtures.patients()[0]
        var session = DemoFixtures.sessions(patient: patient)[0]
        session.poseRecording = PoseRecording(frames: [PoseFrame(timestamp: 0, subjectID: patient.id, joints: []), PoseFrame(timestamp: session.elapsed, subjectID: patient.id, joints: [])])
        let replay = PoseReplaySession(automaticallyTicks: false)
        replay.configure(session: session)
        replay.toggle(); replay.advance(by: 1)
        precondition(replay.playing && replay.position == 1)
        replay.configure(session: session)
        precondition(replay.position == 1 && replay.playing, "Opening a second renderer cannot reset a session")
        replay.selectRep(3)
        let start = session.reps.prefix(2).reduce(0) { $0 + $1.duration }
        precondition(!replay.playing && !replay.wholeSession && replay.position == start)
        replay.toggle(); replay.advance(by: 100)
        precondition(!replay.playing && replay.position == replay.range.upperBound)
        replay.toggle()
        precondition(replay.position == start && replay.playing)
        replay.seek(.infinity)
        precondition(replay.playing && replay.position == start)
        replay.seek(start + 0.5)
        precondition(!replay.playing && replay.position == start + 0.5)
        replay.restart(); precondition(replay.position == start)
        replay.showWholeSession(); precondition(replay.wholeSession && replay.position == 0)
        var different = session; different.id = UUID(); different.poseRecording = nil
        replay.configure(session: different)
        replay.toggle(); precondition(!replay.available && !replay.playing && replay.position == 0)
        replay.clear(); precondition(replay.sessionID == nil && replay.recording == nil)
        print("PASS: shared replay transport, scope/restart/end/seek, renderer reopen, new/empty session lifecycle")
    }
}
