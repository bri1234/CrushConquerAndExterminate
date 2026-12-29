using GameCoreLib.Entity;
using SharpGLTF.Schema2;
using SharpGLTF.Animations;
using SystemMath = System.Numerics;

namespace GameCoreLib.Render;

/// <summary>Samples the supplied rigid node animation and applies simulation-controlled weapon aiming.</summary>
internal sealed class ModelPose
{
    /// <summary>A clip with its animation channels resolved once at load time.</summary>
    private sealed record Clip(float Duration, Curves?[] Channels);

    /// <summary>Reusable interpolators for the animated components of one node.</summary>
    private sealed record Curves(ICurveSampler<SystemMath.Vector3>? Scale,
        ICurveSampler<SystemMath.Quaternion>? Rotation, ICurveSampler<SystemMath.Vector3>? Translation)
    {
        /// <summary>Builds isolated curve samplers, skipping static nodes.</summary>
        internal static Curves? Create(NodeCurveSamplers channels) => channels.HasTransformCurves
            ? new Curves(channels.Scale?.CreateCurveSampler(true), channels.Rotation?.CreateCurveSampler(true),
                channels.Translation?.CreateCurveSampler(true))
            : null;
    }

    /// <summary>Stores only the pose data so the large GLB document can be collected after upload.</summary>
    private sealed record Joint(int Index, int Parent, string Name, Matrix Local, SharpGLTF.Transforms.AffineTransform Rest);

    private readonly Joint[] _nodes;
    private readonly Matrix[] _transforms;
    private readonly float _waist;
    private readonly Clip? _loop;
    private readonly Clip? _shot;

    internal Matrix this[int index] => _transforms[index];

    /// <summary>Finds an animated attachment for a short-lived weapon effect.</summary>
    internal Matrix? Attachment(string name)
    {
        foreach (Joint node in _nodes)
        {
            if (node.Name == name)
            {
                return _transforms[node.Index];
            }
        }

        return null;
    }

    /// <summary>Orders nodes parent first and caches samplers by node index.</summary>
    internal ModelPose(ModelRoot root)
    {
        _nodes = Node.Flatten(root.DefaultScene)
            .Select(node => new Joint(node.LogicalIndex, node.VisualParent?.LogicalIndex ?? -1, node.Name,
                (Matrix)node.LocalMatrix, node.LocalTransform))
            .ToArray();
        _waist = _nodes.FirstOrDefault(node => node.Name == "Body")?.Local.M42 ?? 0;
        _transforms = new Matrix[root.LogicalNodes.Count];
        foreach (Animation animation in root.LogicalAnimations)
        {
            if (animation.Duration <= 0)
            {
                continue;
            }

            var clip = new Clip(animation.Duration,
                root.LogicalNodes.Select(node => Curves.Create(node.GetCurveSamplers(animation))).ToArray());
            if (animation.Name is "Shoot" or "Throw")
            {
                _shot = clip;
            }
            else
            {
                _loop = clip;
            }
        }
    }

    /// <summary>Resolves model orientation including the unrotated grid of wall segments.</summary>
    internal static float BodyYaw(GameEntity entity) => entity switch
    {
        MobileEntity mobile => ModelAlignment.Yaw(mobile.BodyAngle),
        FallingAircraftWreckEntity wreck => ModelAlignment.Yaw(wreck.BodyAngle),
        Fence => 0,
        _ => -MathF.PI / 4,
    };

    /// <summary>Follows the neighbor mask assigned by the wall connection updater.</summary>
    internal static bool IsVisible(string name, GameEntity entity) => name switch
    {
        "West" => (entity.Direction & 1) != 0,
        "East" => (entity.Direction & 2) != 0,
        "North" => (entity.Direction & 4) != 0,
        "South" => (entity.Direction & 8) != 0,
        _ => true,
    };

    /// <summary>Follows movement, flight, building activity and firing state without modifying gameplay.</summary>
    internal void Update(GameEntity entity, float seconds, ModelAnimationController? animation,
        float operatingWeight = 1)
    {
        float motion = operatingWeight * (animation?.Motion ??
            (entity is Building { IsRepairBay: true, IsRepairingVehicle: false } ? 0 : 1));
        if (entity is Fence { DefinitionId: 120 })
        {
            motion = 0;
        }

        float attack = _shot is null ? 0 : operatingWeight * (animation?.Attack ?? 0);
        float time = _loop is null ? 0 : entity is MobileEntity and not Aircraft
            ? animation!.Phase * _loop.Duration
            : seconds % _loop.Duration;
        float shotTime = (_shot?.Duration ?? 0) * (animation?.AttackTime ?? 0);

        float aim = entity.SecondarySprite is { } weapon
            ? ModelAlignment.Yaw(weapon.Angle) - BodyYaw(entity)
            : 0;
        float recoil = operatingWeight * (animation?.Recoil ?? 0);
        Matrix kick = entity is Infantry infantry && recoil > 0
            ? InfantryKick(infantry.DefinitionId, recoil)
            : Matrix.Identity;

        if (entity is Infantry { IdlePoseKind: UnitIdlePoseKind.Pose } idle && attack == 0 && operatingWeight > 0)
        {
            float glance = MathF.Sin(idle.IdlePoseElapsedTicks * .19f);
            kick = Matrix.CreateRotationY(.27f * glance);
        }

        foreach (Joint node in _nodes)
        {
            Matrix local;
            if (entity.SecondarySprite is not null && node.Name is "Mount" or "Turret" or "Crest" or "Gun" or "Dome")
            {
                local = Matrix.CreateRotationY(aim * operatingWeight) * node.Local;
            }
            else
            {
                Curves? loop = motion > 0 && attack < 1 ? _loop?.Channels[node.Index] : null;
                Curves? shot = attack > 0 ? _shot?.Channels[node.Index] : null;
                local = loop is null && shot is null ? node.Local
                    : Blend(node, loop, time, motion, shot, shotTime, attack);
            }

            if (motion > 0 && entity is Vehicle { DefinitionId: 70 or 71 } walker)
            {
                ExtendStride(walker.DefinitionId, node, ref local);
            }

            if (recoil > 0 || kick != Matrix.Identity)
            {
                if (entity is Infantry && IsUpperBody(node.Name))
                {
                    local *= kick;
                }
                else if (node.Name is "Barrel" or "Gatling" or "Gun1" or "Gun-1")
                {
                    // Barrel is a child of the yaw pivot, so local -Z always follows the aim.
                    local.M43 -= recoil * (entity is MobileEntity { DefinitionId: 52 or 53 or 60 } ? 0.055f : 0.12f);
                }
            }

            _transforms[node.Index] = node.Parent >= 0
                ? local * _transforms[node.Parent]
                : local;
        }
    }

    /// <summary>Scale leg travel around the resting pose to match the longer movement cycle.</summary>
    private static void ExtendStride(int id, Joint node, ref Matrix local)
    {
        if (id == 70 && (node.Name.StartsWith("Foot_", StringComparison.Ordinal) ||
            node.Name.StartsWith("Lower_", StringComparison.Ordinal)))
        {
            float gain = node.Name[0] == 'F' ? .4f : .2f;
            local.M43 += (local.M43 - node.Local.M43) * gain;
            local.M42 += (local.M42 - node.Local.M42) * .2f;
        }
        else if (id == 71 && node.Name.StartsWith("Leg", StringComparison.Ordinal))
        {
            Vector3 position = local.Translation;
            position.Z += (position.Z - node.Local.M43) * .75f;
            position.Y += (position.Y - node.Local.M42) * .25f;
            Quaternion rest = Quaternion.CreateFromRotationMatrix(node.Local);
            Quaternion moving = Quaternion.CreateFromRotationMatrix(local);
            local = Matrix.CreateFromQuaternion(Quaternion.Slerp(rest, moving, 1.65f));
            local.Translation = position;
        }
    }

    /// <summary>Keeps the feet planted while moving all rigid upper-body parts as a group.</summary>
    private static bool IsUpperBody(string name) =>
        name is "Body" or "Head" or "Weapon" or "Grenade" or "Cannon" or "Arm1" or "Arm-1"
            or "Forearm1" or "Forearm-1" or "Hand1" or "Hand-1";

    /// <summary>Rotates around the waist. Throwers follow through instead of kicking back.</summary>
    private Matrix InfantryKick(int id, float recoil)
    {
        float angle = recoil * (id switch
        {
            9 or 10 => 0.18f,
            12 or 13 or 14 => -0.035f,
            15 or 16 or 17 => -0.14f,
            _ => -0.09f,
        });
        return Matrix.CreateTranslation(0, -_waist, 0) * Matrix.CreateRotationX(angle)
            * Matrix.CreateTranslation(0, _waist, angle * 0.22f);
    }

    /// <summary>Blends in local space before parent transforms, using rest values for missing tracks.</summary>
    private static Matrix Blend(Joint node, Curves? loop, float time, float motion,
        Curves? shot, float shotTime, float attack)
    {
        var rest = node.Rest;
        var scale = loop?.Scale?.GetPoint(time) ?? rest.Scale;
        var rotation = loop?.Rotation?.GetPoint(time) ?? rest.Rotation;
        var translation = loop?.Translation?.GetPoint(time) ?? rest.Translation;

        if (loop is not null && motion < 1)
        {
            scale = SystemMath.Vector3.Lerp(rest.Scale, scale, motion);
            rotation = SystemMath.Quaternion.Slerp(rest.Rotation, rotation, motion);
            translation = SystemMath.Vector3.Lerp(rest.Translation, translation, motion);
        }

        if (attack > 0)
        {
            scale = SystemMath.Vector3.Lerp(scale, shot?.Scale?.GetPoint(shotTime) ?? rest.Scale, attack);
            rotation = SystemMath.Quaternion.Slerp(rotation, shot?.Rotation?.GetPoint(shotTime) ?? rest.Rotation, attack);
            translation = SystemMath.Vector3.Lerp(translation, shot?.Translation?.GetPoint(shotTime) ?? rest.Translation, attack);
        }

        return Matrix.CreateScale((Vector3)scale) * Matrix.CreateFromQuaternion((Quaternion)rotation)
            * Matrix.CreateTranslation(translation);
    }
}
