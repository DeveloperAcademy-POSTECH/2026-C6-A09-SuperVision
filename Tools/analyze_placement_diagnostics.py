#!/usr/bin/env python3
"""Summarize recorded facts; head displacement alone is not a tracking-fault diagnosis."""
import argparse
import json
import math
from pathlib import Path


def distance(a, b):
    return math.sqrt(sum((a[k] - b[k]) ** 2 for k in ('x', 'y', 'z')))


def summarize(path):
    rows=[]
    incomplete=[]
    for line, text in enumerate(path.read_text().splitlines(), 1):
        try:
            rows.append(json.loads(text))
        except json.JSONDecodeError:
            incomplete.append(line)
    visits=[]
    placements=[i for i,r in enumerate(rows) if r['reason']=='course-after-placement']
    attempts={}
    for index,start in enumerate(placements):
        placed=rows[start]
        visit=placed['visit']
        attempts[visit]=attempts.get(visit,0)+1
        end=placements[index+1] if index+1<len(placements) else len(rows)
        samples=[r for r in rows[start:end] if r['visit']==visit]
        map_row=next((r for r in samples if r['reason']=='minimap-after-placement'), None)
        later=[r for r in samples if r['time']>=placed['time'] and r['head']['present']]
        observed=[r for r in later if r['course']['present'] and r['course']['instance']==placed['course']['instance']]
        evidence=placed.get('poseEvidence') or {}
        visits.append({
            'visit':visit,'attempt':attempts[visit],'platform':placed['platform'],'placement_frame':placed['frame'],
            'tracked_feature_available':placed['trackedAvailable'],'head_tracked_at_placement':placed['headTracked'],
            'head_present':placed['head']['present'],'course_present':placed['course']['present'],
            'head_at_placement':placed['head']['position'],'course_at_placement':placed['course']['position'],
            'legacy_head_valid_at_placement':placed.get('legacyHeadValid'),
            'fresh_applied_pose_ready_at_placement':placed.get('placementPoseReady'),
            'pose_evidence_at_placement':evidence,
            'applied_frame_age_at_placement':placed['frame']-evidence['appliedFrame'] if evidence.get('appliedFrame') else None,
            'pose_readiness_reasons':list(dict.fromkeys((r.get('poseEvidence') or {}).get('reason') for r in samples if r.get('poseEvidence'))),
            'origin_epochs':list(dict.fromkeys((r.get('poseEvidence') or {}).get('originEpoch') for r in samples if r.get('poseEvidence'))),
            'origin_modes':list(dict.fromkeys(r.get('originMode') for r in samples)),
            'motor_height_at_placement_m':placed.get('motorHeight'),
            'max_abs_head_y_in_course_m':max((abs(r.get('headInCourse',{}).get('y',0)) for r in observed),default=0),
            'head_course_distance_at_placement_m':distance(placed['head']['position'],placed['course']['position']) if placed['head']['present'] and placed['course']['present'] else None,
            'max_head_displacement_after_placement_m':max((distance(placed['head']['position'],r['head']['position']) for r in later),default=0),
            'max_course_displacement_m':max((distance(placed['course']['position'],r['course']['position']) for r in observed),default=0),
            'camera_parent_positions':[dict(t) for t in {tuple(sorted(r['cameraParent']['position'].items())) for r in later if r['cameraParent']['present']}],
            'map':None if map_row is None else {
                'frame':map_row['frame'],'wall_built_at_placement':map_row['backdropBuilt'],
                'wall_depth_at_placement_m':map_row['wallDepth'],'position':map_row['minimap']['position'],
                'head_at_map_placement':map_row['head']['position']},
            'first_built_wall_depth_m':next((r['wallDepth'] for r in later if r['backdropBuilt']),None),
            'commands':[r['command'] for r in samples if r['reason']=='command']})
    return {'file':str(path),'records':len(rows),'unreadable_lines':incomplete,'visits':visits,
            'interpretation':'Observed values only. Editor/simulated data cannot establish the device cause; physical head motion must be distinguished from origin/tracking changes.'}


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('trace',type=Path)
    args=parser.parse_args()
    print(json.dumps(summarize(args.trace),ensure_ascii=False,indent=2))
