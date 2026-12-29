/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using System.Reflection;
using GameCoreLib;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Guards the architectural boundary between the deterministic simulation and rendering.
/// </summary>
public sealed class SimulationBoundaryTests
{
    private const string GraphicsNamespace = "Microsoft.Xna.Framework.Graphics";

    /// <summary>
    /// Verifies that no type of the simulation assembly exposes a graphics type.
    /// Everything that needs a graphics device belongs in GameRenderLib.
    /// </summary>
    [Fact]
    public void GameCoreLibDoesNotReferenceGraphicsTypes()
    {
        Assembly simulation = typeof(GameRules).Assembly;
        List<string> violations = [];

        foreach (Type type in simulation.GetTypes())
        {
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic |
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

            foreach (FieldInfo field in type.GetFields(all))
            {
                Record(violations, type, field.Name, field.FieldType);
            }

            foreach (PropertyInfo property in type.GetProperties(all))
            {
                Record(violations, type, property.Name, property.PropertyType);
            }

            foreach (MethodInfo method in type.GetMethods(all))
            {
                Record(violations, type, method.Name, method.ReturnType);
                foreach (ParameterInfo parameter in method.GetParameters())
                {
                    Record(violations, type, method.Name, parameter.ParameterType);
                }
            }

            foreach (ConstructorInfo constructor in type.GetConstructors(all))
            {
                foreach (ParameterInfo parameter in constructor.GetParameters())
                {
                    Record(violations, type, ".ctor", parameter.ParameterType);
                }
            }
        }

        Assert.True(
            violations.Count == 0,
            "The deterministic simulation must not depend on rendering: " +
                string.Join(", ", violations));
    }

    /// <summary>
    /// Records a violation when a member signature names a MonoGame graphics type.
    /// </summary>
    /// <param name="violations">The collected violations.</param>
    /// <param name="owner">The declaring type.</param>
    /// <param name="member">The inspected member name.</param>
    /// <param name="type">The type used by the member.</param>
    private static void Record(List<string> violations, Type owner, string member, Type type)
    {
        Type candidate = type.IsByRef || type.IsArray || type.IsPointer
            ? type.GetElementType() ?? type
            : type;
        foreach (Type inspected in candidate.IsGenericType
                     ? candidate.GetGenericArguments().Append(candidate)
                     : [candidate])
        {
            if (inspected.Namespace == GraphicsNamespace)
            {
                violations.Add($"{owner.Name}.{member} uses {inspected.Name}");
            }
        }
    }
}
