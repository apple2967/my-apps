# 내 앱 모음

내가 만든 앱을 한곳에서 받고, 열고, 새 버전으로 바꾸는 윈도우 프로그램이에요.

**[내 앱 모음 받기](https://github.com/apple2967/my-apps/releases/latest/download/MyApps.exe)** (윈도우 10, 11)

처음 열 때 파란 경고 창이 뜨면 **추가 정보**, **실행**을 차례로 누르세요. 개인이 만든 프로그램이라 나오는 창이에요.

## 들어 있는 앱

- **공부 타이머**: 정한 시간 동안 게임을 막아요.
- **토익 한 달 훈련장**: 웹 앱
- **타르코프 보조 앱**: 웹 앱

## 새 버전이 퍼지는 순서

1. `python3 release.py <앱 이름> <exe 파일>`이 `apps.ini`를 고치고 `dist/<앱 이름>-<버전>.exe`를 만들어요.
2. GitHub Releases에 `<앱 이름>-<버전>` 태그로 그 exe를 먼저 올려요.
3. 그다음 `apps.ini`를 올려요.
4. 공부 타이머는 5분마다, 내 앱 모음은 켜져 있는 동안 2분마다 `apps.ini`를 봐요. GitHub가 파일을 5분쯤 기억해 두기 때문에 보통 10분 안에 바뀌어요.

받은 파일은 크기, SHA-256, 앱 이름, 버전이 `apps.ini`와 모두 같을 때만 써요.

## 웹 앱을 더할 때

`apps.ini`에 칸을 하나 더 적으면 모든 컴퓨터의 목록에 나타나요.

```ini
[앱-이름]
name=화면에 보일 이름
about=한 줄 설명
kind=web
icon=icons 폴더의 그림 이름
url=https://...
```

exe 앱은 `kind=exe`로 적고, `소스/공통/Feed.cs`를 함께 넣어서 빌드해요.

글꼴은 Pretendard이고 SIL Open Font License를 따라요.
