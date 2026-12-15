.PHONY: build test run clean
build:
	bash Scripts/build-app.sh
test:
	bash Scripts/test.sh
run: build
	open "dist/VS Code Switcher.app"
clean:
	swift package clean
