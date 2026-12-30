set -x
ffmpeg -loglevel error -f lavfi -i testsrc=size=1280x720:rate=25 -f lavfi -i sine -t 90 -c:v libx264 -pix_fmt yuv420p -c:a aac -movflags +faststart h264.mp4
ffmpeg -loglevel error -f lavfi -i testsrc=size=1280x720:rate=25 -t 90 -c:v libx265 -pix_fmt yuv420p hevc.mkv
python3 -m http.server 9000 >http.log 2>&1 &
adb install -g debug.apk && python3 ci/cast_test.py debug
adb uninstall com.beam.app
adb install -g release.apk && python3 ci/cast_test.py release
cat http.log
