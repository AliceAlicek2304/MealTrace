import 'dart:io';

String materialIconsFontPath() {
  final fontPath = [
    'bin',
    'cache',
    'artifacts',
    'material_fonts',
    'MaterialIcons-Regular.otf',
  ].join(Platform.pathSeparator);

  final configuredRoot = Platform.environment['FLUTTER_ROOT'];
  if (configuredRoot != null && configuredRoot.isNotEmpty) {
    final configuredFont =
        '${Directory(configuredRoot).path}${Platform.pathSeparator}$fontPath';
    if (File(configuredFont).existsSync()) return configuredFont;
  }

  var current = File(Platform.resolvedExecutable).parent;
  while (true) {
    final isFlutterRoot =
        File('${current.path}${Platform.pathSeparator}bin${Platform.pathSeparator}flutter.bat')
            .existsSync() ||
        File('${current.path}${Platform.pathSeparator}bin${Platform.pathSeparator}flutter')
            .existsSync();
    if (isFlutterRoot) {
      final font = '${current.path}${Platform.pathSeparator}$fontPath';
      if (File(font).existsSync()) return font;
    }
    if (current.path == current.parent.path) break;
    current = current.parent;
  }

  throw StateError('Could not locate the Flutter Material Icons font.');
}
