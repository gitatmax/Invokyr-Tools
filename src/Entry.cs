using System;
using Items;

namespace InvokyrItemSpawner;

internal sealed class Entry
{
	public SOTool Tool;

	public string Label;

	public string Raw;

	public string Official;

	public Action Run;

	public string Hold = "";

	public string Id;

	public string Key
	{
		get
		{
			string text = Id;
			if (text == null)
			{
				if (Run == null)
				{
					return "item:" + Raw;
				}
				text = "cmd:" + Label;
			}
			return text;
		}
	}
}
