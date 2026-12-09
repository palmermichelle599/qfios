using QFApp.Services.HeCai.model;
using QFApp.Services.HeCai.utils;

namespace QFApp.Services.HeCai.mvcs.model;

public class NoteBookModel : BaseViewModel
{
	private static NoteBookModel? instance;

	private string _path = "notebook_options";

	private string input = "";

	public static NoteBookModel Instance
	{
		get
		{
			if (instance == null)
			{
				instance = new NoteBookModel();
			}
			return instance;
		}
	}

	public string Input
	{
		get
		{
			return input;
		}
		set
		{
			if (!(input == value))
			{
				input = value;
				LivePlayerPrefs.SetString(_path, "input", input);
				RaisePropertyChanged("Input");
			}
		}
	}

	public NoteBookModel()
	{
		if (LivePlayerPrefs.HasKey(_path, "input"))
		{
			input = LivePlayerPrefs.GetString(_path, "input");
		}
	}

	public void Add(string _input)
	{
		Input = (Input + "\r\n\r\n" + _input + "\r\n----------------------------------").TrimStart();
	}

	public void Save()
	{
		LivePlayerPrefs.Save();
	}
}
