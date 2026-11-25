// ==========================================
// KEYCE CODE - Test d'exécution Go
// ==========================================
package main

import (
	"fmt"
	"runtime"
)

func main() {
	fmt.Println("=== [KEYCE CODE] Test d'exécution Go ===")
	fmt.Printf("Version Go : %s\n", runtime.Version())
	fmt.Printf("Architecture : %s/%s\n", runtime.GOOS, runtime.GOARCH)

	fmt.Println("SUCCÈS : Le programme Go s'est exécuté avec succès dans KEYCE CODE !")
}
