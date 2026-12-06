using System;
using UnityEngine;

namespace InvokyrItemSpawner;

public sealed class SpawnerBehaviour : MonoBehaviour
{
	public SpawnerBehaviour(IntPtr ptr)
		: base(ptr)
	{
	}

	private void Update()
	{
		try
		{
			Spawner.Tick();
		}
		catch (Exception data)
		{
			Plugin.Logger.LogError(data);
		}
	}

	private void OnGUI()
	{
		Spawner.Draw();
	}

	private void OnDisable()
	{
		try
		{
			Spawner.ReleaseGameInput();
		}
		catch
		{
		}
	}
}
