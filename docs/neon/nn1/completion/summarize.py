"""Validate the configured economy checkpoints and compare final match replays."""

import hashlib
import json
from pathlib import Path
import statistics

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]


def read(path):
    """Read a recorded artifact without altering it."""
    return json.loads(path.read_text())


def digest(path):
    """Identify exact artifact bytes."""
    return hashlib.sha256(path.read_bytes()).hexdigest()


def outcomes(report, policy):
    """Exclude only wall-clock duration from complete final states and timelines."""
    rows = []
    for row in report['Episodes']:
        assert row['HeldOut'] and not row['Validation']
        result = dict(row[policy])
        result.pop('Seconds')
        rows.append({'Episode': row['Episode'], 'Outcome': result})
    assert len(rows) == 36
    return sorted(rows, key=lambda row: row['Episode'])


def main():
    """Report quality and practical qualification separately for each seed."""
    registration = read(HERE / 'final-registration.json')
    assert registration['Seeds'] == [1729, 2718, 31415]
    runs = []
    common_reference = common_archive = None
    for checkpoint in registration['Checkpoints']:
        seed = checkpoint['Seed']
        assert digest(ROOT / checkpoint['Model']) == checkpoint['ModelSha256']
        assert digest(ROOT / checkpoint['Configuration']) == checkpoint['ConfigurationSha256']
        original_path = ROOT / f'training-runs/neon-nn1-completion-final-{seed}/report.json'
        replay_path = ROOT / f'training-runs/neon-nn1-completion-replay-{seed}/report.json'
        original, replay = read(original_path), read(replay_path)
        assert original['Split'] == replay['Split'] == 'final-test'
        assert outcomes(original, 'Neural') == outcomes(replay, 'Neural')
        reference, archive = outcomes(original, 'Reference'), outcomes(original, 'Baseline')
        assert reference == outcomes(replay, 'Reference')
        if common_reference is None:
            common_reference, common_archive = reference, archive
        assert reference == common_reference and archive == common_archive
        acceptance = original['Acceptance']
        losses = [loss for row in original['Episodes'] for loss in row['Neural']['LossResults']]
        depletions = [row['Neural']['Depletion'] for row in original['Episodes']
                      if row['Neural']['Depletion']['DepletionTick'] is not None]
        practical = (not acceptance['RecoveryIssues'] and acceptance['ReadyForExtendedValidation']
                     and acceptance['PairedReferenceDifference'] > 0 and acceptance['PairedBaselineDifference'] > 0)
        runs.append({'Seed': seed, 'NeuralMean': original['HeldOutNeural'],
                     'ReferenceMean': original['HeldOutReference'], 'Acceptance': acceptance,
                     'ExactSavedModelReplay': True, 'PracticalQualificationPassed': practical,
                     'Losses': len(losses), 'MinimumPostReplacementIncome': min(x['IncomeAfterReplacement'] for x in losses),
                     'Depletions': len(depletions), 'MinimumFreshOilDelivered': min(x['FreshOilDelivered'] for x in depletions),
                     'FinalReportSha256': digest(original_path), 'ReplayReportSha256': digest(replay_path)})
    result = {'Complete': True, 'Seeds': registration['Seeds'], 'RepresentativeSeed': registration['RepresentativeSeed'],
              'OriginalNN1QualityAccepted': all(run['Acceptance']['NN1ChecksPassed'] for run in runs),
              'PracticalQualificationPassed': all(run['PracticalQualificationPassed'] for run in runs),
              'MeanReferenceDifference': statistics.mean(run['Acceptance']['PairedReferenceDifference'] for run in runs),
              'MeanArchivedDifference': statistics.mean(run['Acceptance']['PairedBaselineDifference'] for run in runs),
              'FinalMatches': 324, 'ReplayMatches': 216, 'CommonReferenceAndArchiveOutcomesMatch': True,
              'DefaultPromoted': False, 'FinalTestsSelectedModels': False, 'Runs': runs}
    output = ROOT / 'training-runs' / 'neon-nn1-completion'
    output.mkdir(parents=True, exist_ok=True)
    (output / 'results.json').write_text(json.dumps(result, indent=2) + '\n')
    print(json.dumps({key: value for key, value in result.items() if key != 'Runs'}, indent=2))


if __name__ == '__main__':
    main()
