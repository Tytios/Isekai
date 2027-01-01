extends SceneTree
## Rend les trois calques du dessin du livre (chapitre 1) en octets bruts, pour peindre.py.
## Usage : godot --headless --path . -s Tools/dessin_reflet/calques.gd -- <dossier>

func _init() -> void:
	for layer in ["piece", "enfants", "encre"]:
		var image := Image.new()
		image.load_svg_from_string(FileAccess.get_file_as_string("res://Tools/dessin_reflet/%s.svg" % layer), 1.0)
		image.convert(Image.FORMAT_RGBA8)
		print(layer, image.get_size())
		FileAccess.open("%s/%s.raw" % [OS.get_cmdline_user_args()[0], layer], FileAccess.WRITE).store_buffer(image.get_data())
	quit()
