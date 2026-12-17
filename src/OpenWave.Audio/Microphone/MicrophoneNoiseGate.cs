/*
 * This file is part of OpenWave P2P Radio <https://github.com/StevenJDH/OpenWave-P2P-Radio>.
 * Copyright (C) 2026-2027 Steven Jenkins De Haro.
 *
 * OpenWave P2P Radio is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * OpenWave P2P Radio is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with OpenWave P2P Radio.  If not, see <http://www.gnu.org/licenses/>.
 */

namespace OpenWave.Audio.Microphone;

/// <summary>
/// Soft noise gate on the existing 48-kHz mono PCM stream. The detector follows
/// smoothed, post-gain RMS. The audio envelope changes per sample to avoid clicks.
/// </summary>
public sealed class MicrophoneNoiseGate
{
    public const int DefaultThresholdDb = -40;
    public const int MinimumThresholdDb = -60;
    public const int MaximumThresholdDb = -10;
    public const int AttackMilliseconds = 10;
    public const int HoldMilliseconds = 150;
    public const int ReleaseMilliseconds = 200;
    public const int HysteresisDb = 3;

    // -120 dBFS in normalized linear RMS, well below every gate threshold.
    private const double DetectorSilenceFloorRms = 0.000001d;

    private readonly int _sampleRate;
    private readonly double _attackStep;
    private readonly double _releaseStep;
    private readonly int _holdSamples;
    private double _detectorRms;
    private double _envelope;
    private int _remainingHoldSamples;

    public MicrophoneNoiseGate(int sampleRate = AudioEngine.SampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 8_000);
        _sampleRate = sampleRate;
        _attackStep = 1d - Math.Exp(-1d / (sampleRate * AttackMilliseconds / 1_000d));
        _releaseStep = 1d - Math.Exp(-1d / (sampleRate * ReleaseMilliseconds / 1_000d));
        _holdSamples = sampleRate * HoldMilliseconds / 1_000;
    }

    /// <summary>
    /// True while the RMS detector has opened the gate (including hold).
    /// </summary>
    public bool IsOpen { get; private set; }

    /// <summary>
    /// Smoothed post-gain mono detector level, before gate attenuation, in dBFS.
    /// </summary>
    public double DetectorRmsDb => _detectorRms > 0d
        ? 20d * Math.Log10(_detectorRms)
        : double.NegativeInfinity;

    /// <summary>
    /// Process one PCM block in place. Disabled mode is bit-for-bit transparent, and
    /// enabling it later fades from the existing level rather than cutting abruptly.
    /// </summary>
    public bool Process(Span<short> samples, bool enabled, int thresholdDb)
    {
        if (!enabled)
        {
            IsOpen = false;
            _detectorRms = 0d;
            _remainingHoldSamples = 0;
            _envelope = 1d;

            return false;
        }

        if (samples.IsEmpty)
        {
            return IsOpen;
        }

        thresholdDb = Math.Clamp(thresholdDb, MinimumThresholdDb, MaximumThresholdDb);

        var openLevel = Math.Pow(10d, thresholdDb / 20d);
        var closeLevel = Math.Pow(10d, (thresholdDb - HysteresisDb) / 20d);

        double energy = 0d;

        foreach (var sample in samples)
        {
            var value = sample / 32768d;

            energy += value * value;
        }

        var rms = Math.Sqrt(energy / samples.Length);

        UpdateDetector(rms, samples.Length);

        if (!IsOpen)
        {
            if (_detectorRms >= openLevel)
            {
                IsOpen = true;
                _remainingHoldSamples = _holdSamples;
            }
        }
        else if (_detectorRms >= closeLevel)
        {
            _remainingHoldSamples = _holdSamples;
        }
        else
        {
            _remainingHoldSamples = Math.Max(0, _remainingHoldSamples - samples.Length);

            if (_remainingHoldSamples == 0)
            {
                IsOpen = false;
            }
        }

        var target = IsOpen ? 1d : 0d;
        var step = IsOpen ? _attackStep : _releaseStep;

        for (var index = 0; index < samples.Length; index++)
        {
            _envelope += (target - _envelope) * step;
            samples[index] = (short)Math.Clamp(
                Math.Round(samples[index] * _envelope), short.MinValue, short.MaxValue);
        }

        return IsOpen;
    }

    private void UpdateDetector(double rms, int sampleCount)
    {
        // Fast rise for speech, slower fall to avoid flutter between syllables.
        var seconds = (double)sampleCount / _sampleRate;
        var smoothingTime = rms > _detectorRms ? 0.015d : 0.060d;
        var detectorStep = 1d - Math.Exp(-seconds / smoothingTime);

        _detectorRms += (rms - _detectorRms) * detectorStep;

        // Only discard the decayed residual of actual zero-valued PCM when the
        // gate is closed. Nonzero input, however quiet, must remain measurable.
        if (!IsOpen && rms == 0d && _detectorRms <= DetectorSilenceFloorRms)
        {
            _detectorRms = 0d;
        }
    }
}
