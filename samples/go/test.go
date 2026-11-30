package main

import (
	"fmt"
	"runtime"
)

func main() {
	fmt.Println("=== [KEYCE CODE] Test d/execution Go ===")
	fmt.Printf("Version Go : %s\n", runtime.Version())
	fmt.Printf("Architecture : %s/%s\n", runtime.GOOS, runtime.GOARCH)

	fmt.Println("SUCCES : Le programme Go s/est execute avec succes dans KEYCE CODE !")
}
