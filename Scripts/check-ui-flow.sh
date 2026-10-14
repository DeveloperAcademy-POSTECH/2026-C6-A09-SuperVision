#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p .build/checks
# These boundaries are intentionally usable without SwiftUI, RealityKit or a model runtime.
sources=(
  SuperVision/Core/Models/*.swift
  SuperVision/Core/Data/*.swift
  SuperVision/Core/PoseTracking/*.swift
  SuperVision/Core/Measurement/*.swift
  SuperVision/Core/Replay/*.swift
  SuperVision/Core/Localization/*.swift
  SuperVision/Infrastructure/*.swift
  SuperVision/Infrastructure/PoseTracking/ProbPose/StereoGeometry.swift
  SuperVision/Infrastructure/PoseTracking/ProbPose/BodyJoint.swift
  SuperVision/Infrastructure/PoseTracking/ProbPose/TargetLock.swift
  SuperVision/Infrastructure/PoseTracking/ProbPose/JointDepthConsistencyGate.swift
  DebugTools/Fixtures/*.swift
  DebugTools/PatientSimulation/DummyPoseKinematics.swift
  DebugTools/PatientSimulation/PatientSimulation.swift
  SuperVision/App/ClinicalStore.swift
  Tests/Logic/*.swift
)
xcrun swiftc -D DEBUG -parse-as-library "${sources[@]}" -o .build/checks/clinical-flow
SV_LOCALIZATION_RESOURCES="$PWD/SuperVision/Resources" .build/checks/clinical-flow
